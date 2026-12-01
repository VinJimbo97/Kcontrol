using System.Threading.Channels;
using KControl.Core.Input;

namespace KControl.Prototype;

/// <summary>
/// Fase 2 · Bloqueo: el primer teclado en el que pulses una tecla queda bloqueado
/// (sus teclas ya no llegan a Windows), los demás siguen normales.
/// Ctrl + Alt + Esc en cualquier teclado = pánico: desbloquea todo y sale.
/// </summary>
internal static class BlockMode
{
    private enum ReportKind
    {
        Key,
        KeyboardSelected,
        Panic,
    }

    /// <summary>Lo que el hilo de input le cuenta al hilo de consola. Struct: sin basura por tecla.</summary>
    private readonly record struct Report(ReportKind Kind, KeyEvent Event, InputDecision Decision);

    public static async Task RunAsync(IInputSource source, IReadOnlyList<KeyboardDevice> keyboards, CancellationToken cancellationToken)
    {
        var blocker = new KeyBlocker();
        var panic = new CtrlAltHotkeyDetector(CtrlAltHotkeyDetector.Esc);
        var selectedDevice = 0; // solo lo toca el hilo de input

        var channel = Channel.CreateUnbounded<Report>(new UnboundedChannelOptions
        {
            SingleReader = true,
            SingleWriter = true,
        });

        ConsoleUi.WriteLine(ConsoleColor.Yellow, "Pulsa una tecla en el teclado que quieres BLOQUEAR...");

        // ---- Hilo de input: solo lógica rápida, nada de consola ----
        source.Start((in KeyEvent e) =>
        {
            // 1. El pánico se revisa ANTES que nada, para que funcione incluso desde el teclado bloqueado.
            if (panic.Process(e))
            {
                blocker.Enabled = false;
                channel.Writer.TryWrite(new Report(ReportKind.Panic, e, InputDecision.Block));
                return InputDecision.Block; // nos tragamos ese Esc para que no le llegue al juego
            }

            // 2. Primera tecla pulsada: elige qué teclado bloquear (como hará la UI en la Fase 5).
            //    Un atajo (Ctrl/Alt/Win o algo pulsado con ellos) no cuenta como elección.
            if (selectedDevice == 0 && e.IsKeyDown
                && !blocker.IsShortcutModifier(e.DeviceId, e.KeyCode) && !blocker.IsShortcutModifierHeld(e.DeviceId))
            {
                selectedDevice = e.DeviceId;
                blocker.SetBlocked(selectedDevice, true);
                channel.Writer.TryWrite(new Report(ReportKind.KeyboardSelected, e, InputDecision.Block));
            }

            // 3. Decisión normal.
            var decision = blocker.Process(e);
            channel.Writer.TryWrite(new Report(ReportKind.Key, e, decision));
            return decision;
        });

        // ---- Hilo principal: imprime lo que pasa ----
        var held = new HashSet<(int Device, ushort Key)>();
        try
        {
            await foreach (var report in channel.Reader.ReadAllAsync(cancellationToken))
            {
                var e = report.Event;
                switch (report.Kind)
                {
                    case ReportKind.KeyboardSelected:
                        var hardwareId = FindHardwareId(keyboards, e.DeviceId);
                        ConsoleUi.Separator();
                        ConsoleUi.WriteLine(ConsoleColor.Red, $"Teclado {e.DeviceId} BLOQUEADO ({hardwareId}).");
                        Console.WriteLine("Sus teclas ya no llegan a Windows; los demás teclados siguen normales.");
                        Console.WriteLine("Prueba a escribir en el Bloc de notas con los dos teclados.");
                        ConsoleUi.WriteLine(ConsoleColor.Yellow, $"Pánico: {panic.Description} en cualquier teclado. Salir: Ctrl+C.");
                        Console.WriteLine("Atajos: manteniendo Ctrl, Alt o Win, el teclado bloqueado vuelve a ser teclado.");
                        ConsoleUi.Separator();
                        break;

                    case ReportKind.Panic:
                        ConsoleUi.WriteLine(ConsoleColor.Red, $"¡PÁNICO! ({panic.Description} en el teclado {e.DeviceId}) → bloqueo desactivado, liberando teclados.");
                        return;

                    case ReportKind.Key:
                        PrintKey(e, report.Decision, held);
                        break;
                }
            }
        }
        catch (OperationCanceledException)
        {
            // Ctrl+C
        }
    }

    private static void PrintKey(in KeyEvent e, InputDecision decision, HashSet<(int, ushort)> held)
    {
        var name = KeyCodes.GetName(e.KeyCode);
        var tag = decision == InputDecision.Block ? "  [BLOQUEADA]" : "";

        if (e.IsKeyDown)
        {
            if (!held.Add((e.DeviceId, e.KeyCode))) return; // auto-repetición
            ConsoleUi.WriteLine(ConsoleUi.ColorFor(e.DeviceId), $"Teclado {e.DeviceId} presionó {name}{tag}");
        }
        else
        {
            held.Remove((e.DeviceId, e.KeyCode));
            ConsoleUi.WriteLine(ConsoleColor.DarkGray, $"Teclado {e.DeviceId} soltó {name}{tag}");
        }
    }

    private static string FindHardwareId(IReadOnlyList<KeyboardDevice> keyboards, int deviceId)
    {
        foreach (var kb in keyboards)
        {
            if (kb.DeviceId == deviceId) return kb.HardwareId;
        }
        return "desconocido";
    }
}
