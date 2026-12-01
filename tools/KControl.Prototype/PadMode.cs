using System.Diagnostics;
using System.Threading.Channels;
using KControl.Core.Input;
using KControl.Core.Output;

namespace KControl.Prototype;

/// <summary>
/// Fase 3 · Control virtual: el teclado elegido se bloquea y se convierte en un mando Xbox 360.
/// Mapeo HARDCODEADO (en la Fase 4 vendrá de un perfil JSON).
/// </summary>
internal static class PadMode
{
    // Distribución clásica de fighting games en mando de Xbox 360:
    //   U I O  →  X  Y  RB   (puños)
    //   J K L  →  A  B  RT   (patadas)
    private static readonly Dictionary<ushort, ControllerButton> Mapping = new()
    {
        [0x0011] = ControllerButton.DPadUp,        // W
        [0x001E] = ControllerButton.DPadLeft,      // A
        [0x001F] = ControllerButton.DPadDown,      // S
        [0x0020] = ControllerButton.DPadRight,     // D
        [0x0016] = ControllerButton.X,             // U
        [0x0017] = ControllerButton.Y,             // I
        [0x0018] = ControllerButton.RightShoulder, // O
        [0x0024] = ControllerButton.A,             // J
        [0x0025] = ControllerButton.B,             // K
        [0x0026] = ControllerButton.RightTrigger,  // L
        [0x001C] = ControllerButton.Start,         // Enter
        [0x000E] = ControllerButton.Back,          // Backspace
    };

    private enum ReportKind
    {
        Button,
        KeyboardSelected,
        Panic,
    }

    private readonly record struct Report(ReportKind Kind, KeyEvent Event, ControllerButton Button, long LatencyTicks);

    public static async Task RunAsync(
        IInputSource source,
        IVirtualControllerHost host,
        IReadOnlyList<KeyboardDevice> keyboards,
        CancellationToken cancellationToken)
    {
        using var pad = host.CreateXbox360Controller();
        pad.Connect();

        ConsoleUi.WriteLine(ConsoleColor.Green, "Mando Xbox 360 virtual conectado. Abre joy.cpl (Win+R → joy.cpl) para verlo.");
        PrintMapping();
        ConsoleUi.WriteLine(ConsoleColor.Yellow, "Pulsa una tecla en el teclado que será el MANDO...");

        var blocker = new KeyBlocker();
        var panic = new PanicKeyDetector();
        var selectedDevice = 0; // solo lo toca el hilo de input

        var channel = Channel.CreateUnbounded<Report>(new UnboundedChannelOptions
        {
            SingleReader = true,
            SingleWriter = true,
        });

        // ---- Hilo de input: el camino caliente tecla → botón ----
        source.Start((in KeyEvent e) =>
        {
            if (panic.Process(e))
            {
                // Soltar todos los botones ANTES de nada: que el personaje no se quede caminando solo.
                if (pad.ReleaseAll()) pad.SubmitReport();
                blocker.Enabled = false;
                channel.Writer.TryWrite(new Report(ReportKind.Panic, e, default, 0));
                return InputDecision.Block;
            }

            if (selectedDevice == 0 && e.IsKeyDown)
            {
                selectedDevice = e.DeviceId;
                blocker.SetBlocked(selectedDevice, true);
                channel.Writer.TryWrite(new Report(ReportKind.KeyboardSelected, e, default, 0));
            }

            var decision = blocker.Process(e);

            // Solo las teclas que realmente se tragó el bloqueo mueven el mando
            // (así la pulsación y la liberación de cada botón siempre van en pareja).
            if (decision == InputDecision.Block
                && e.DeviceId == selectedDevice
                && Mapping.TryGetValue(e.KeyCode, out var button)
                && pad.SetButton(button, e.IsKeyDown))
            {
                pad.SubmitReport();
                var latency = Stopwatch.GetTimestamp() - e.Timestamp;
                channel.Writer.TryWrite(new Report(ReportKind.Button, e, button, latency));
            }

            return decision;
        });

        // ---- Hilo principal: consola + estadísticas de latencia ----
        var latencies = new List<long>();
        try
        {
            await foreach (var report in channel.Reader.ReadAllAsync(cancellationToken))
            {
                var e = report.Event;
                switch (report.Kind)
                {
                    case ReportKind.KeyboardSelected:
                        ConsoleUi.Separator();
                        ConsoleUi.WriteLine(ConsoleColor.Red,
                            $"Teclado {e.DeviceId} es ahora el MANDO (jugador {PlayerLabel(pad)}). Sus teclas ya no llegan a Windows.");
                        ConsoleUi.WriteLine(ConsoleColor.Yellow,
                            $"Pánico: {PanicKeyDetector.Description} en cualquier teclado. Salir: Ctrl+C desde un teclado NO bloqueado.");
                        ConsoleUi.Separator();
                        break;

                    case ReportKind.Panic:
                        ConsoleUi.WriteLine(ConsoleColor.Red, $"¡PÁNICO! ({PanicKeyDetector.Description} en el teclado {e.DeviceId}) → botones soltados, liberando teclados.");
                        return;

                    case ReportKind.Button:
                        latencies.Add(report.LatencyTicks);
                        var arrow = e.IsKeyDown ? "▼" : "▲";
                        var color = e.IsKeyDown ? ConsoleUi.ColorFor(e.DeviceId) : ConsoleColor.DarkGray;
                        ConsoleUi.WriteLine(color,
                            $"{arrow} {KeyCodes.GetName(e.KeyCode),-10} → {report.Button,-14} {ToMicroseconds(report.LatencyTicks),7:F1} µs");
                        break;
                }
            }
        }
        catch (OperationCanceledException)
        {
            // Ctrl+C
        }
        finally
        {
            // Parar la captura ANTES de que `using var pad` desconecte el mando,
            // para que el hilo de input no lo use mientras desaparece.
            source.Stop();
            PrintLatencySummary(latencies);
        }
    }

    private static string PlayerLabel(IVirtualController pad) =>
        pad.PlayerIndex >= 0 ? (pad.PlayerIndex + 1).ToString() : "?";

    private static void PrintMapping()
    {
        Console.WriteLine("Mapeo (fijo en esta fase):");
        Console.WriteLine("  W A S D   → Cruceta (D-pad)");
        Console.WriteLine("  U I O     → X  Y  RB");
        Console.WriteLine("  J K L     → A  B  RT");
        Console.WriteLine("  Enter     → Start      Backspace → Back");
        Console.WriteLine();
    }

    private static double ToMicroseconds(long ticks) => ticks * 1_000_000.0 / Stopwatch.Frequency;

    private static void PrintLatencySummary(List<long> latencies)
    {
        if (latencies.Count == 0) return;

        latencies.Sort();
        long sum = 0;
        foreach (var l in latencies) sum += l;

        var p50 = latencies[latencies.Count / 2];
        var p99 = latencies[Math.Min(latencies.Count - 1, (int)(latencies.Count * 0.99))];

        ConsoleUi.Separator();
        Console.WriteLine($"Latencia tecla → mando ({latencies.Count} cambios de botón):");
        Console.WriteLine($"  mín {ToMicroseconds(latencies[0]):F1} µs · mediana {ToMicroseconds(p50):F1} µs · " +
                          $"p99 {ToMicroseconds(p99):F1} µs · máx {ToMicroseconds(latencies[^1]):F1} µs · " +
                          $"media {ToMicroseconds(sum / latencies.Count):F1} µs");
    }
}
