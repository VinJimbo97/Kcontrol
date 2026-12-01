using System.Diagnostics;
using System.Threading.Channels;
using KControl.Core.Input;
using KControl.Core.Output;

namespace KControl.Prototype;

/// <summary>
/// Fase 3 · Control virtual (multi-jugador): cada teclado en el que pulses una tecla se bloquea
/// y se convierte en un mando Xbox 360 nuevo (hasta 4). Los teclados que no toques siguen normales.
/// Mapeo HARDCODEADO e igual para todos (en la Fase 4 vendrá de un perfil JSON por teclado).
/// </summary>
internal static class PadMode
{
    private const int MaxPads = IVirtualControllerHost.MaxControllers;
    private const int MaxDeviceId = 32;

    // Distribución clásica de fighting games en mando de Xbox 360:
    //   U I O  →  X  Y  RB   (puños)
    //   J K L  →  A  B  RT   (patadas)
    // Todos los jugadores usan LAS MISMAS teclas, cada uno en su teclado: esa es la idea del proyecto.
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
        KeyboardJoined,
        Panic,
    }

    private readonly record struct Report(ReportKind Kind, KeyEvent Event, int Slot, ControllerButton Button, long LatencyTicks);

    public static async Task RunAsync(
        IInputSource source,
        IVirtualControllerHost host,
        CancellationToken cancellationToken)
    {
        // Los mandos se CREAN ahora (objetos en memoria) pero se CONECTAN cuando un teclado se une:
        // así el juego solo ve tantos mandos como jugadores haya.
        var pads = new IVirtualController[MaxPads];
        for (var i = 0; i < MaxPads; i++) pads[i] = host.CreateXbox360Controller();

        // ready[slot] = el mando ya está conectado y el hilo de input puede usarlo.
        // Lo escribe el hilo principal (tras Connect) y lo lee el de input → Volatile.
        var ready = new bool[MaxPads];

        // Estado que SOLO toca el hilo de input:
        var deviceToSlot = new int[MaxDeviceId + 1]; // 0 = sin mando; si no, slot + 1
        var nextSlot = 0;

        var blocker = new KeyBlocker(MaxDeviceId);
        var panic = new PanicKeyDetector(MaxDeviceId);

        var channel = Channel.CreateUnbounded<Report>(new UnboundedChannelOptions
        {
            SingleReader = true,
            SingleWriter = true,
        });

        PrintIntro();

        // ---- Hilo de input: el camino caliente tecla → botón ----
        source.Start((in KeyEvent e) =>
        {
            if (panic.Process(e))
            {
                // Soltar todos los botones ANTES de nada: que ningún personaje se quede caminando solo.
                for (var i = 0; i < MaxPads; i++)
                {
                    if (Volatile.Read(ref ready[i]) && pads[i].ReleaseAll()) pads[i].SubmitReport();
                }
                blocker.Enabled = false;
                channel.Writer.TryWrite(new Report(ReportKind.Panic, e, -1, default, 0));
                return InputDecision.Block;
            }

            var device = e.DeviceId;
            if (device <= 0 || device > MaxDeviceId) return InputDecision.Pass;

            // ¿Teclado nuevo? Se une como el siguiente jugador.
            // Un atajo (Alt+Tab en el teclado de alguien que no juega) NO cuenta como unirse.
            if (deviceToSlot[device] == 0 && e.IsKeyDown && nextSlot < MaxPads && blocker.Enabled
                && !blocker.IsShortcutModifier(e.KeyCode) && !blocker.IsShortcutModifierHeld(device))
            {
                var newSlot = nextSlot++;
                deviceToSlot[device] = newSlot + 1;
                blocker.SetBlocked(device, true);
                // Conectar un mando tarda milisegundos (Windows "enchufa" un dispositivo):
                // eso NO se hace aquí, se lo pedimos al hilo principal.
                channel.Writer.TryWrite(new Report(ReportKind.KeyboardJoined, e, newSlot, default, 0));
            }

            var decision = blocker.Process(e);

            var slot = deviceToSlot[device] - 1;
            if (decision == InputDecision.Block
                && slot >= 0
                && Volatile.Read(ref ready[slot])
                && Mapping.TryGetValue(e.KeyCode, out var button)
                && pads[slot].SetButton(button, e.IsKeyDown))
            {
                pads[slot].SubmitReport();
                var latency = Stopwatch.GetTimestamp() - e.Timestamp;
                channel.Writer.TryWrite(new Report(ReportKind.Button, e, slot, button, latency));
            }

            return decision;
        });

        // ---- Hilo principal: conectar mandos, consola y estadísticas ----
        var latencies = new List<long>();
        try
        {
            await foreach (var report in channel.Reader.ReadAllAsync(cancellationToken))
            {
                var e = report.Event;
                switch (report.Kind)
                {
                    case ReportKind.KeyboardJoined:
                        var pad = pads[report.Slot];
                        pad.Connect();
                        Volatile.Write(ref ready[report.Slot], true); // desde aquí el hilo de input lo usa
                        ConsoleUi.WriteLine(SlotColor(report.Slot),
                            $"★ Teclado {e.DeviceId} → MANDO {report.Slot + 1} conectado{WindowsPlayer(pad)}. Sus teclas ya no llegan a Windows.");
                        break;

                    case ReportKind.Panic:
                        ConsoleUi.WriteLine(ConsoleColor.Red,
                            $"¡PÁNICO! ({PanicKeyDetector.Description} en el teclado {e.DeviceId}) → botones soltados, liberando teclados.");
                        return;

                    case ReportKind.Button:
                        latencies.Add(report.LatencyTicks);
                        var arrow = e.IsKeyDown ? "▼" : "▲";
                        var color = e.IsKeyDown ? SlotColor(report.Slot) : ConsoleColor.DarkGray;
                        ConsoleUi.WriteLine(color,
                            $"Mando {report.Slot + 1} {arrow} {KeyCodes.GetName(e.KeyCode),-10} → {report.Button,-14} {ToMicroseconds(report.LatencyTicks),8:F1} µs");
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
            // Parar la captura ANTES de desconectar los mandos,
            // para que el hilo de input no use un mando mientras desaparece.
            source.Stop();
            foreach (var pad in pads) pad.Dispose();
            PrintLatencySummary(latencies);
        }
    }

    private static void PrintIntro()
    {
        Console.WriteLine("Mapeo (fijo en esta fase, igual para todos los teclados):");
        Console.WriteLine("  W A S D   → Cruceta (D-pad)");
        Console.WriteLine("  U I O     → X  Y  RB");
        Console.WriteLine("  J K L     → A  B  RT");
        Console.WriteLine("  Enter     → Start      Backspace → Back");
        Console.WriteLine();
        ConsoleUi.WriteLine(ConsoleColor.Yellow,
            $"Pulsa una tecla en CADA teclado que quieras usar como mando (hasta {MaxPads}). El orden decide el número de mando.");
        ConsoleUi.WriteLine(ConsoleColor.Yellow,
            $"Pánico: {PanicKeyDetector.Description} en cualquier teclado. Salir: Ctrl+C.");
        ConsoleUi.WriteLine(ConsoleColor.Yellow,
            "Atajos: manteniendo Ctrl, Alt o Win, un teclado-mando vuelve a ser teclado (Alt+Tab, Alt+F4, Win...).");
        Console.WriteLine("Abre joy.cpl (Win+R → joy.cpl) para ver los mandos.");
        ConsoleUi.Separator();
    }

    private static ConsoleColor SlotColor(int slot) => slot switch
    {
        0 => ConsoleColor.Cyan,
        1 => ConsoleColor.Magenta,
        2 => ConsoleColor.Green,
        _ => ConsoleColor.Yellow,
    };

    /// <summary>El número de jugador de Windows (la luz del mando) puede no coincidir si hay mandos reales conectados.</summary>
    private static string WindowsPlayer(IVirtualController pad) =>
        pad.PlayerIndex >= 0 ? $" (Windows: jugador {pad.PlayerIndex + 1})" : "";

    private static double ToMicroseconds(long ticks) => ticks * 1_000_000.0 / Stopwatch.Frequency;

    private static void PrintLatencySummary(List<long> latencies)
    {
        if (latencies.Count == 0) return;

        // Posición del peor caso (antes de ordenar), para saber si fue el primer botón (arranque en frío).
        var worstIndex = 0;
        for (var i = 1; i < latencies.Count; i++)
        {
            if (latencies[i] > latencies[worstIndex]) worstIndex = i;
        }

        var sorted = new List<long>(latencies);
        sorted.Sort();
        long sum = 0;
        foreach (var l in sorted) sum += l;

        var p50 = sorted[sorted.Count / 2];
        var p99 = sorted[Math.Min(sorted.Count - 1, (int)(sorted.Count * 0.99))];

        ConsoleUi.Separator();
        Console.WriteLine($"Latencia tecla → mando ({sorted.Count} cambios de botón):");
        Console.WriteLine($"  mín {ToMicroseconds(sorted[0]):F1} µs · mediana {ToMicroseconds(p50):F1} µs · " +
                          $"p99 {ToMicroseconds(p99):F1} µs · máx {ToMicroseconds(sorted[^1]):F1} µs (cambio #{worstIndex + 1}) · " +
                          $"media {ToMicroseconds(sum / sorted.Count):F1} µs");
    }
}
