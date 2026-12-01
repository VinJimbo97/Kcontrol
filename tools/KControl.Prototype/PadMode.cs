using System.Diagnostics;
using System.Threading.Channels;
using KControl.Core.Input;
using KControl.Core.Mapping;
using KControl.Core.Output;
using KControl.Core.Profiles;

namespace KControl.Prototype;

/// <summary>
/// Fases 3–4 · Mandos con perfiles: cada teclado en el que pulses una tecla se convierte en un
/// mando Xbox 360 (hasta 4), usando los perfiles JSON de <see cref="ProfileLibrary.DefaultDirectory"/>.
/// Mando 1 usa el 1.er perfil, mando 2 el 2.º... (si hay menos perfiles que mandos, se repite el primero).
/// </summary>
internal static class PadMode
{
    private const int MaxPads = IVirtualControllerHost.MaxControllers;

    private readonly record struct Report(RouteResult Result, KeyEvent Event, long LatencyTicks);

    public static async Task<int> RunAsync(IInputSource source, IVirtualControllerHost host, CancellationToken cancellationToken)
    {
        var profiles = LoadProfiles();
        if (profiles.Count == 0) return 1;

        var router = new InputRouter();
        var pads = new IVirtualController[MaxPads];
        for (var i = 0; i < MaxPads; i++) pads[i] = host.CreateXbox360Controller();

        // Estado del hilo principal: teclado → (número de mando, perfil)
        var players = new Dictionary<int, (int Slot, Profile Profile)>();

        var channel = Channel.CreateUnbounded<Report>(new UnboundedChannelOptions
        {
            SingleReader = true,
            SingleWriter = true,
        });

        PrintIntro();
        router.IdentifyNewKeyboards = true;

        // ---- Hilo de input: TODO el camino caliente está en InputRouter ----
        source.Start((in KeyEvent e) =>
        {
            var decision = router.Process(e, out var result);
            if (result.Kind != RouteResultKind.None)
            {
                var latency = result.Kind == RouteResultKind.ControllerUpdated ? Stopwatch.GetTimestamp() - e.Timestamp : 0;
                channel.Writer.TryWrite(new Report(result, e, latency));
            }
            return decision;
        });

        // ---- Hilo principal ----
        var latencies = new List<long>();
        try
        {
            await foreach (var report in channel.Reader.ReadAllAsync(cancellationToken))
            {
                var result = report.Result;
                var e = report.Event;
                switch (result.Kind)
                {
                    case RouteResultKind.KeyboardIdentified:
                        Join(router, pads, players, profiles, result.DeviceId);
                        break;

                    case RouteResultKind.ControllerUpdated:
                        latencies.Add(report.LatencyTicks);
                        var slot = players.TryGetValue(e.DeviceId, out var p) ? p.Slot : -1;
                        var arrow = e.IsKeyDown ? "▼" : "▲";
                        var color = e.IsKeyDown ? SlotColor(slot) : ConsoleColor.DarkGray;
                        ConsoleUi.WriteLine(color,
                            $"Mando {slot + 1} {arrow} {KeyCodes.GetName(e.KeyCode),-10} → [{result.Buttons}]".PadRight(60) +
                            $"{ToMicroseconds(report.LatencyTicks),8:F1} µs");
                        break;

                    case RouteResultKind.Panic:
                        ConsoleUi.WriteLine(ConsoleColor.Red,
                            $"¡PÁNICO! ({PanicKeyDetector.Description} en el teclado {result.DeviceId}) → botones soltados, liberando teclados.");
                        return 0;
                }
            }
        }
        catch (OperationCanceledException)
        {
            // Ctrl+C
        }
        finally
        {
            // Parar la captura ANTES de desconectar los mandos.
            source.Stop();
            foreach (var pad in pads) pad.Dispose();
            PrintLatencySummary(latencies);
        }

        return 0;
    }

    private static void Join(
        InputRouter router,
        IVirtualController[] pads,
        Dictionary<int, (int Slot, Profile Profile)> players,
        IReadOnlyList<Profile> profiles,
        int deviceId)
    {
        var slot = players.Count;
        if (slot >= MaxPads)
        {
            router.Unassign(deviceId); // quitar la reserva: vuelve a ser teclado
            ConsoleUi.WriteLine(ConsoleColor.Yellow, $"Teclado {deviceId}: ya hay {MaxPads} mandos (máximo de XInput).");
            return;
        }

        var profile = profiles[slot < profiles.Count ? slot : 0];
        var pad = pads[slot];

        // Conectar tarda milisegundos: se hace aquí (hilo principal), nunca en el de input.
        // Mientras tanto el teclado está "reservado": sus teclas se bloquean pero no mueven nada.
        pad.Connect();
        router.Assign(deviceId, profile, pad);
        players[deviceId] = (slot, profile);

        if (players.Count == MaxPads) router.IdentifyNewKeyboards = false;

        var windows = pad.PlayerIndex >= 0 ? $", Windows: jugador {pad.PlayerIndex + 1}" : "";
        ConsoleUi.WriteLine(SlotColor(slot),
            $"★ Teclado {deviceId} → MANDO {slot + 1} con perfil \"{profile.Name}\" " +
            $"(SOCD H: {profile.Socd.Horizontal}, V: {profile.Socd.Vertical}{windows})");
    }

    private static List<Profile> LoadProfiles()
    {
        var dir = ProfileLibrary.DefaultDirectory;
        if (ProfileLibrary.EnsureDefaults(dir))
        {
            ConsoleUi.WriteLine(ConsoleColor.Green, "Se creó el perfil de ejemplo fighting-wasd.json.");
        }

        Console.WriteLine($"Perfiles en {dir}:");
        var valid = new List<Profile>();
        foreach (var result in ProfileLibrary.LoadAll(dir))
        {
            var file = Path.GetFileName(result.Path);
            if (result.IsValid)
            {
                valid.Add(result.Profile!);
                ConsoleUi.WriteLine(ConsoleColor.Green, $"  ✔ {file} → \"{result.Profile!.Name}\" ({result.Profile.Bindings.Count} teclas)");
            }
            else
            {
                ConsoleUi.WriteLine(ConsoleColor.Red, $"  ✖ {file} (se ignora):");
                foreach (var error in result.Errors) ConsoleUi.WriteLine(ConsoleColor.Red, $"      - {error}");
            }
        }

        if (valid.Count == 0)
        {
            ConsoleUi.WriteLine(ConsoleColor.Red, "No hay ningún perfil válido. Corrige los errores o borra los archivos para regenerar el de ejemplo.");
        }
        Console.WriteLine();
        return valid;
    }

    private static void PrintIntro()
    {
        ConsoleUi.WriteLine(ConsoleColor.Yellow,
            $"Pulsa una tecla en CADA teclado que quieras usar como mando (hasta {MaxPads}). El orden decide el número de mando y su perfil.");
        ConsoleUi.WriteLine(ConsoleColor.Yellow,
            $"Pánico: {PanicKeyDetector.Description} en cualquier teclado. Salir: Ctrl+C. Atajos: mantén Ctrl, Alt o Win.");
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

    private static double ToMicroseconds(long ticks) => ticks * 1_000_000.0 / Stopwatch.Frequency;

    private static void PrintLatencySummary(List<long> latencies)
    {
        if (latencies.Count == 0) return;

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
        Console.WriteLine($"Latencia tecla → mando ({sorted.Count} cambios):");
        Console.WriteLine($"  mín {ToMicroseconds(sorted[0]):F1} µs · mediana {ToMicroseconds(p50):F1} µs · " +
                          $"p99 {ToMicroseconds(p99):F1} µs · máx {ToMicroseconds(sorted[^1]):F1} µs (cambio #{worstIndex + 1}) · " +
                          $"media {ToMicroseconds(sum / sorted.Count):F1} µs");
    }
}
