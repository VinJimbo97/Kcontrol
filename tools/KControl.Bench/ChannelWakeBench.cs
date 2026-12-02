using System.Diagnostics;
using System.Collections.Concurrent;
using System.Threading.Channels;

/// <summary>
/// Mide lo que le cuesta al HILO DE INPUT escribir un evento para la UI, según cómo lee la UI.
/// </summary>
/// <remarks>
/// <para>
/// "Lector esperando" (como la UI antes de este cambio): la UI hace <c>await ReadAsync</c> con un
/// SynchronizationContext (el Dispatcher de WPF). Cada <c>TryWrite</c> completa ese await y publica la
/// continuación en el contexto: el hilo que escribe paga esa publicación (objetos + despertar a otro hilo).
/// </para>
/// <para>
/// "Lector con TryRead" (ahora): la UI vacía el canal con un temporizador. Escribir solo encola.
/// </para>
/// Aquí el SynchronizationContext es un hilo con una cola propia, que hace el papel del Dispatcher.
/// Ojo: este falso Dispatcher no crea objetos al publicar; el de WPF sí (un DispatcherOperation por
/// Post), así que en la app real "antes" además generaba basura en el hilo de input. Lo que sí mide
/// bien es el tiempo: despertar a otro hilo cuesta mucho más que encolar.
/// </remarks>
public static class ChannelWakeBench
{
    public readonly record struct Result(double MedianNs, double P99Ns, double MaxNs, double BytesPerEvent, int Events);

    private const int Events = 20_000;

    public static Result WaitingReader()
    {
        var channel = Channel.CreateUnbounded<long>(new UnboundedChannelOptions { SingleReader = true, SingleWriter = true });
        using var ui = new FakeDispatcher();
        var handled = 0;

        // El "bucle de eventos" de la UI antigua, corriendo en el contexto del falso Dispatcher.
        ui.Post(async () =>
        {
            await foreach (var _ in channel.Reader.ReadAllAsync()) Volatile.Write(ref handled, handled + 1);
        });

        return Measure(channel.Writer, waitUntilHandled: i =>
        {
            // Esperar a que la UI procese el evento y vuelva a quedarse esperando (lo normal entre teclas).
            var spin = new SpinWait();
            while (Volatile.Read(ref handled) < i + 1) spin.SpinOnce(sleep1Threshold: -1);
            Thread.Sleep(0);
        }, after: () => channel.Writer.TryComplete());
    }

    public static Result PollingReader()
    {
        var channel = Channel.CreateBounded<long>(new BoundedChannelOptions(1024)
        {
            SingleReader = true,
            SingleWriter = true,
            FullMode = BoundedChannelFullMode.DropOldest,
        });

        // La UI nueva: un temporizador que vacía el canal con TryRead (aquí, en el mismo hilo entre muestras).
        return Measure(channel.Writer, waitUntilHandled: _ =>
        {
            while (channel.Reader.TryRead(out var _)) { }
        }, after: () => { });
    }

    private static Result Measure(ChannelWriter<long> writer, Action<int> waitUntilHandled, Action after)
    {
        for (var i = 0; i < 2_000; i++) { writer.TryWrite(i); waitUntilHandled(i); } // calentar

        var samples = new long[Events];
        long bytes = 0;
        for (var i = 0; i < Events; i++)
        {
            var before = GC.GetAllocatedBytesForCurrentThread();
            var start = Stopwatch.GetTimestamp();
            writer.TryWrite(i);
            samples[i] = Stopwatch.GetTimestamp() - start;
            bytes += GC.GetAllocatedBytesForCurrentThread() - before;
            waitUntilHandled(2_000 + i);
        }
        after();

        Array.Sort(samples);
        static double Ns(long t) => t * 1_000_000_000.0 / Stopwatch.Frequency;
        return new Result(Ns(samples[Events / 2]), Ns(samples[Events * 99 / 100]), Ns(samples[^1]), (double)bytes / Events, Events);
    }

    /// <summary>Un hilo con una cola de trabajos y su SynchronizationContext: lo mismo que hace el Dispatcher.</summary>
    private sealed class FakeDispatcher : SynchronizationContext, IDisposable
    {
        private readonly BlockingCollection<(SendOrPostCallback, object?)> _queue = new();
        private readonly Thread _thread;

        public FakeDispatcher()
        {
            _thread = new Thread(() =>
            {
                SetSynchronizationContext(this);
                foreach (var (callback, state) in _queue.GetConsumingEnumerable()) callback(state);
            }) { IsBackground = true, Name = "Fake UI" };
            _thread.Start();
        }

        public void Post(Func<Task> work) => Post(_ => _ = work(), null);

        public override void Post(SendOrPostCallback d, object? state) => _queue.Add((d, state));

        public void Dispose() => _queue.CompleteAdding();
    }
}
