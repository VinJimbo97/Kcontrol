// KControl · Prototipo de consola (Fases 1–4)
//
// Uso:
//   dotnet run --project tools/KControl.Prototype            → menú
//   dotnet run --project tools/KControl.Prototype -- detect  → Fase 1: detección
//   dotnet run --project tools/KControl.Prototype -- block   → Fase 2: bloqueo + pánico
//   dotnet run --project tools/KControl.Prototype -- pad     → Fases 3–4: teclados → mandos Xbox 360 con perfiles

using System.Text;
using KControl.Input.Interception;
using KControl.Output.ViGEm;
using KControl.Prototype;

Console.OutputEncoding = Encoding.UTF8;
Console.Title = "KControl · Prototipo";
KControl.Input.Windows.PowerThrottling.DisableForCurrentProcess();
KControl.Core.Mapping.InputRouter.WarmUp();

InterceptionInputSource source;
try
{
    source = new InterceptionInputSource();
}
catch (InterceptionNotAvailableException ex)
{
    ConsoleUi.WriteLine(ConsoleColor.Red, $"✖ {ex.Message}");
    return 1;
}

// `using` garantiza Dispose() al salir (incluso con excepción): se quita el filtro y se liberan los teclados.
using (source)
{
    var keyboards = source.GetKeyboards();
    ConsoleUi.PrintKeyboards(keyboards);

    var mode = args.Length > 0 ? args[0].ToLowerInvariant() : AskMode();

    using var cts = new CancellationTokenSource();
    Console.CancelKeyPress += (_, e) =>
    {
        e.Cancel = true; // no matar el proceso de golpe: salir ordenadamente para hacer Dispose
        cts.Cancel();
    };

    switch (mode)
    {
        case "1" or "detect":
            Console.Title = "KControl · Fase 1: detección";
            await DetectMode.RunAsync(source, cts.Token);
            break;

        case "2" or "block":
            Console.Title = "KControl · Fase 2: bloqueo";
            await BlockMode.RunAsync(source, keyboards, cts.Token);
            break;

        case "3" or "pad":
            Console.Title = "KControl · Fase 4: mandos con perfiles";
            ViGEmControllerHost host;
            try
            {
                host = new ViGEmControllerHost();
            }
            catch (VirtualControllerNotAvailableException ex)
            {
                ConsoleUi.WriteLine(ConsoleColor.Red, $"✖ {ex.Message}");
                return 1;
            }

            using (host)
            {
                if (await PadMode.RunAsync(source, host, cts.Token) != 0) return 1;
            }
            break;

        default:
            ConsoleUi.WriteLine(ConsoleColor.Red, $"Modo desconocido: {mode}");
            return 2;
    }

    if (source.LastHandlerError is { } error)
    {
        ConsoleUi.WriteLine(ConsoleColor.Yellow, $"Aviso: el handler falló al menos una vez: {error.Message}");
    }
}

Console.WriteLine("Captura detenida. Teclados liberados.");
return 0;

static string AskMode()
{
    Console.WriteLine("¿Qué quieres probar?");
    Console.WriteLine("  1) Detectar teclas (Fase 1)");
    Console.WriteLine("  2) Bloquear un teclado + tecla de pánico (Fase 2)");
    Console.WriteLine("  3) Teclados → mandos Xbox 360 con perfiles JSON (Fases 3–4)");
    Console.Write("> ");
    var key = Console.ReadKey(intercept: true).KeyChar.ToString();
    Console.WriteLine(key);
    Console.WriteLine();
    return key;
}
