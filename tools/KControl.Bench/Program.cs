// KControl · Bench (Fase 6)
//
// Separa la latencia "tecla → mando" en sus partes, para saber DÓNDE se va el tiempo:
//   1. Nuestro código: InputRouter.Process (bloqueo + perfil + SOCD) con un mando nulo.
//   2. El canal hacia la UI (Channel<T>.TryWrite), y lo que cuesta si la UI espera con await (2b).
//   3. El driver: SubmitReport de un mando Xbox 360 real de ViGEm.
//
// Uso:  dotnet run -c Release --project tools/KControl.Bench            (prioridad como la app)
//       dotnet run -c Release --project tools/KControl.Bench -- --normal (prioridad normal, para comparar)
//       dotnet run -c Release --project tools/KControl.Bench -- --old-priority (proceso High, como antes)
// No toca los teclados (no usa Interception). Crea un mando virtual unos segundos.

using System.Diagnostics;
using System.Runtime;
using System.Threading.Channels;
using KControl.Core.Input;
using KControl.Core.Mapping;
using KControl.Core.Output;
using KControl.Core.Profiles;
using KControl.Output.ViGEm;

#if DEBUG
Console.ForegroundColor = ConsoleColor.Yellow;
Console.WriteLine("⚠ Estás en Debug: los números serán peores. Usa: dotnet run -c Release --project tools/KControl.Bench");
Console.ResetColor();
#endif

Console.OutputEncoding = System.Text.Encoding.UTF8;

// Mismas condiciones que la app: proceso Normal y el hilo que mide en TIME_CRITICAL + MMCSS (como el de input).
// --old-priority: como la app antes (proceso en Alta, hilo en Highest), para comparar.
var lowLatency = args.Contains("--normal") ? "prioridad normal"
    : args.Contains("--old-priority") ? "prioridad antigua (proceso High)" : "prioridad como la app";
if (args.Contains("--old-priority"))
{
    Process.GetCurrentProcess().PriorityClass = ProcessPriorityClass.High;
    Thread.CurrentThread.Priority = ThreadPriority.Highest;
}
else if (!args.Contains("--normal"))
{
    KControl.Input.Windows.ThreadScheduling.SetCurrentThreadTimeCritical();
    KControl.Input.Windows.ThreadScheduling.JoinGamesTask();
}

Console.WriteLine($"KControl · Bench   ({lowLatency}) · .NET {Environment.Version} · Stopwatch {Stopwatch.Frequency / 1_000_000.0:F0} MHz");
Console.WriteLine(new string('─', 78));

// ---------------------------------------------------------------- 1. Router
{
    var router = new InputRouter();
    router.Assign(1, DefaultProfiles.FightingWasd(), new NullVirtualController());
    router.Assign(5, DefaultProfiles.FightingWasd(), new NullVirtualController());

    // Teclas de una partida: caminar, SOCD (A+D), golpes, repeticiones y otro jugador.
    var events = new List<KeyEvent>();
    foreach (var key in new ushort[] { 0x20, 0x1E, 0x24, 0x25, 0x11, 0x16 })
    {
        events.Add(new KeyEvent(1, key, KeyFlags.None, 0));
        events.Add(new KeyEvent(1, key, KeyFlags.None, 0));
        events.Add(new KeyEvent(5, key, KeyFlags.None, 0));
    }
    foreach (var key in new ushort[] { 0x20, 0x1E, 0x24, 0x25, 0x11, 0x16 })
    {
        events.Add(new KeyEvent(1, key, KeyFlags.Up, 0));
        events.Add(new KeyEvent(5, key, KeyFlags.Up, 0));
    }
    var sequence = events.ToArray();

    const int rounds = 100_000;
    for (var i = 0; i < 10_000; i++) foreach (var e in sequence) router.Process(e, out _); // calentar

    var watch = new Stopwatch(); // creado ANTES de medir bytes (el propio cronómetro es un objeto)
    var gcBefore = GC.CollectionCount(0);
    var bytesBefore = GC.GetAllocatedBytesForCurrentThread();
    watch.Start();
    for (var i = 0; i < rounds; i++)
    {
        foreach (var e in sequence) router.Process(e, out _);
    }
    watch.Stop();
    var total = (long)rounds * sequence.Length;

    Print("1. InputRouter.Process (nuestro código)",
        $"{watch.Elapsed.TotalNanoseconds / total,8:F1} ns/tecla",
        $"{total:N0} teclas · {GC.GetAllocatedBytesForCurrentThread() - bytesBefore} bytes asignados · {GC.CollectionCount(0) - gcBefore} GCs");
}

// ---------------------------------------------------------------- 2. Canal
{
    var channel = Channel.CreateUnbounded<(int, long)>(new UnboundedChannelOptions { SingleReader = true, SingleWriter = true });
    const int n = 2_000_000;
    for (var i = 0; i < 10_000; i++) { channel.Writer.TryWrite((i, i)); channel.Reader.TryRead(out _); }

    var watch = Stopwatch.StartNew();
    for (var i = 0; i < n; i++)
    {
        channel.Writer.TryWrite((i, i));
        channel.Reader.TryRead(out _);
    }
    watch.Stop();

    Print("2. Channel.TryWrite (+TryRead) hacia la UI", $"{watch.Elapsed.TotalNanoseconds / n,8:F1} ns/evento", $"{n:N0} eventos");
}

// ---------------------------------------------------------------- 2b. Cómo lee la UI
{
    var waiting = ChannelWakeBench.WaitingReader();
    var polling = ChannelWakeBench.PollingReader();
    Print("2b. TryWrite con la UI esperando en await (antes)",
        $"{waiting.MedianNs,8:F0} ns mediana",
        $"p99 {waiting.P99Ns:F0} · máx {waiting.MaxNs:F0} ns · {waiting.BytesPerEvent:F0} bytes/evento en el hilo de input");
    Print("2b. TryWrite con la UI vaciando por temporizador (ahora)",
        $"{polling.MedianNs,8:F0} ns mediana",
        $"p99 {polling.P99Ns:F0} · máx {polling.MaxNs:F0} ns · {polling.BytesPerEvent:F0} bytes/evento en el hilo de input");
}

// ---------------------------------------------------------------- 3. ViGEm
try
{
    using var host = new ViGEmControllerHost();
    using var pad = host.CreateXbox360Controller();
    pad.Connect();
    Thread.Sleep(1500); // dar tiempo a Windows a "enchufar" el mando (carga el driver de Xbox)

    const int n = 5_000;
    for (var i = 0; i < 200; i++) { pad.SetButton(ControllerButton.A, i % 2 == 0); pad.SubmitReport(); }

    var samples = new long[n];
    var padBytesBefore = GC.GetAllocatedBytesForCurrentThread();
    for (var i = 0; i < n; i++)
    {
        pad.SetButton(ControllerButton.A, i % 2 == 0);
        var start = Stopwatch.GetTimestamp();
        pad.SubmitReport();
        samples[i] = Stopwatch.GetTimestamp() - start;
    }
    var padBytes = GC.GetAllocatedBytesForCurrentThread() - padBytesBefore;
    pad.ReleaseAll();
    pad.SubmitReport();

    Array.Sort(samples);
    Print("3. ViGEm SubmitReport (driver)",
        $"{Us(samples[n / 2]),8:F1} µs mediana",
        $"mín {Us(samples[0]):F1} · p90 {Us(samples[n * 9 / 10]):F1} · p99 {Us(samples[n * 99 / 100]):F1} · máx {Us(samples[^1]):F1} µs ({n:N0} informes) · {(double)padBytes / n:F0} bytes/informe");
}
catch (VirtualControllerNotAvailableException ex)
{
    Print("3. ViGEm SubmitReport (driver)", "   (omitido)", ex.Message);
}

Console.WriteLine(new string('─', 78));
Console.WriteLine("Latencia que ve la app ≈ 1 + 3 (el canal corre en paralelo, no suma).");
return;

static double Us(long ticks) => ticks * 1_000_000.0 / Stopwatch.Frequency;

static void Print(string title, string main, string detail)
{
    Console.WriteLine(title);
    Console.ForegroundColor = ConsoleColor.Cyan;
    Console.Write($"   {main}");
    Console.ResetColor();
    Console.WriteLine($"   {detail}");
}
