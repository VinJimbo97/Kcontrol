// KControl · Prototipo de consola — Fase 1 (Detección)
//
// Lista los teclados que ve Interception e imprime en tiempo real "Teclado X presionó Y".
// NO bloquea nada: toda tecla se reenvía a Windows tal cual.
//
// Arquitectura (la misma que tendrá la app final):
//   [hilo de input, prioridad alta]  --TryWrite-->  [canal]  --lee-->  [hilo principal: consola]
// El hilo de input solo copia un struct al canal y reenvía la tecla; NUNCA escribe en consola,
// porque Console.WriteLine es lentísimo (milisegundos) y bloquearía las teclas mientras tanto.

using System.Text;
using System.Threading.Channels;
using KControl.Core.Input;
using KControl.Input.Interception;

Console.OutputEncoding = Encoding.UTF8;
Console.Title = "KControl · Prototipo (Fase 1: detección)";

InterceptionInputSource source;
try
{
    source = new InterceptionInputSource();
}
catch (InterceptionNotAvailableException ex)
{
    WriteColor(ConsoleColor.Red, $"✖ {ex.Message}");
    return 1;
}

using (source)
{
    var keyboards = source.GetKeyboards();
    Console.WriteLine($"Teclados detectados por Interception: {keyboards.Count}");
    foreach (var kb in keyboards)
    {
        WriteColor(ColorFor(kb.DeviceId), $"  Teclado {kb.DeviceId}: {kb.HardwareId}");
    }
    Console.WriteLine();
    Console.WriteLine("Presiona teclas en cualquier teclado. Ctrl+C para salir.");
    Console.WriteLine(new string('─', 60));

    // Canal sin límite, 1 escritor (hilo de input) y 1 lector (este hilo): la variante más rápida.
    var channel = Channel.CreateUnbounded<KeyEvent>(new UnboundedChannelOptions
    {
        SingleReader = true,
        SingleWriter = true,
    });

    using var cts = new CancellationTokenSource();
    Console.CancelKeyPress += (_, e) =>
    {
        e.Cancel = true; // no matar el proceso de golpe: salir ordenadamente para hacer Dispose
        cts.Cancel();
    };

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
        await foreach (var e in channel.Reader.ReadAllAsync(cts.Token))
        {
            var key = (e.DeviceId, e.KeyCode);
            var name = KeyCodes.GetName(e.KeyCode);

            if (e.IsKeyDown)
            {
                if (!held.Add(key)) continue; // repetición
                WriteColor(ColorFor(e.DeviceId), $"Teclado {e.DeviceId} presionó {name}");
            }
            else
            {
                held.Remove(key);
                WriteColor(ConsoleColor.DarkGray, $"Teclado {e.DeviceId} soltó {name}");
            }
        }
    }
    catch (OperationCanceledException)
    {
        // Ctrl+C
    }

    if (source.LastHandlerError is { } error)
    {
        WriteColor(ConsoleColor.Yellow, $"Aviso: el handler falló al menos una vez: {error.Message}");
    }
}

Console.WriteLine("Captura detenida. Teclados liberados.");
return 0;

static ConsoleColor ColorFor(int deviceId) => (deviceId % 6) switch
{
    1 => ConsoleColor.Cyan,
    2 => ConsoleColor.Magenta,
    3 => ConsoleColor.Green,
    4 => ConsoleColor.Yellow,
    5 => ConsoleColor.Blue,
    _ => ConsoleColor.White,
};

static void WriteColor(ConsoleColor color, string text)
{
    var previous = Console.ForegroundColor;
    Console.ForegroundColor = color;
    Console.WriteLine(text);
    Console.ForegroundColor = previous;
}
