using System.Threading.Channels;
using KControl.Core.Input;

namespace KControl.Prototype;

/// <summary>
/// Fase 1 · Detección: imprime "Teclado X presionó Y" sin bloquear nada.
/// </summary>
/// <remarks>
/// Arquitectura (la misma que tendrá la app final):
///   [hilo de input, prioridad alta] --TryWrite--> [canal] --lee--> [hilo principal: consola]
/// El hilo de input solo copia un struct al canal y reenvía la tecla; NUNCA escribe en consola,
/// porque Console.WriteLine es lentísimo (milisegundos) y retrasaría las teclas.
/// </remarks>
internal static class DetectMode
{
    public static async Task RunAsync(IInputSource source, CancellationToken cancellationToken)
    {
        Console.WriteLine("Presiona teclas en cualquier teclado. Ctrl+C para salir.");
        ConsoleUi.Separator();

        // Canal sin límite, 1 escritor (hilo de input) y 1 lector (este hilo): la variante más rápida.
        var channel = Channel.CreateUnbounded<KeyEvent>(new UnboundedChannelOptions
        {
            SingleReader = true,
            SingleWriter = true,
        });

        // Este lambda corre en el hilo de input. Solo encola y deja pasar la tecla.
        source.Start((in KeyEvent e) =>
        {
            channel.Writer.TryWrite(e);
            return InputDecision.Pass;
        });

        // Para no imprimir la auto-repetición (mantener una tecla pulsada genera "presionó" sin parar).
        var held = new HashSet<(int Device, ushort Key)>();

        try
        {
            await foreach (var e in channel.Reader.ReadAllAsync(cancellationToken))
            {
                var name = KeyCodes.GetName(e.KeyCode);
                if (e.IsKeyDown)
                {
                    if (!held.Add((e.DeviceId, e.KeyCode))) continue;
                    ConsoleUi.WriteLine(ConsoleUi.ColorFor(e.DeviceId), $"Teclado {e.DeviceId} presionó {name}");
                }
                else
                {
                    held.Remove((e.DeviceId, e.KeyCode));
                    ConsoleUi.WriteLine(ConsoleColor.DarkGray, $"Teclado {e.DeviceId} soltó {name}");
                }
            }
        }
        catch (OperationCanceledException)
        {
            // Ctrl+C
        }
    }
}
