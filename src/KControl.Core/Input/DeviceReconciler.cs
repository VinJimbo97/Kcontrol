namespace KControl.Core.Input;

/// <summary>Lo que se sabe del teclado de un jugador.</summary>
/// <param name="Slot">Jugador (0–3).</param>
/// <param name="DeviceId">Teclado que usa AHORA, o null si está esperando reconexión (o no tiene).</param>
/// <param name="HardwareId">HardwareId del teclado asignado; null si el jugador no tiene teclado.</param>
public sealed record PlayerDeviceBinding(int Slot, int? DeviceId, string? HardwareId);

public enum PlayerDeviceChangeKind
{
    /// <summary>El teclado del jugador ya no está (o en su número hay OTRO teclado).</summary>
    Disconnected,

    /// <summary>Apareció un teclado nuevo que es, sin ambigüedad, el que el jugador perdió.</summary>
    Reconnected,
}

/// <param name="Slot">Jugador.</param>
/// <param name="Kind">Qué pasó.</param>
/// <param name="DeviceId">Disconnected: el teclado perdido. Reconnected: el nuevo número del teclado.</param>
public readonly record struct PlayerDeviceChange(int Slot, PlayerDeviceChangeKind Kind, int DeviceId);

/// <summary>
/// Compara la lista de teclados de antes y de ahora y decide qué jugadores perdieron su teclado
/// y cuáles lo recuperaron. Lógica pura (sin drivers): se llama periódicamente desde la app.
/// </summary>
/// <remarks>
/// <para>
/// Por qué no basta con el número de teclado: Interception numera los teclados por "huecos" (1–10).
/// Al desenchufar uno, su hueco queda libre y el siguiente teclado que se enchufe puede ocuparlo.
/// Por eso un jugador se considera desconectado si su número desaparece O si ahora tiene otro HardwareId.
/// </para>
/// <para>
/// Reconexión automática SOLO si no hay dudas:
/// <list type="bullet">
///   <item>El teclado candidato tiene el mismo HardwareId que el perdido.</item>
///   <item>Es un teclado que acaba de APARECER (no estaba en la lista anterior). Así nunca "robamos" un
///         teclado idéntico que ya estaba conectado y que alguien usa para escribir.</item>
///   <item>Hay exactamente un jugador esperando ese HardwareId y exactamente un candidato.
///         Con dos teclados idénticos desenchufados a la vez no se puede saber cuál es cuál: el usuario
///         los vuelve a asignar a mano ("pulsa una tecla").</item>
/// </list>
/// </para>
/// </remarks>
public static class DeviceReconciler
{
    public static IReadOnlyList<PlayerDeviceChange> Reconcile(
        IReadOnlyList<PlayerDeviceBinding> players,
        IReadOnlyList<KeyboardDevice> previousDevices,
        IReadOnlyList<KeyboardDevice> currentDevices)
    {
        var changes = new List<PlayerDeviceChange>();
        var current = new Dictionary<int, string>();
        foreach (var device in currentDevices) current[device.DeviceId] = device.HardwareId;

        var used = new HashSet<int>();      // teclados que siguen siendo de un jugador conectado
        var waiting = new List<PlayerDeviceBinding>();

        // 1. ¿Siguen ahí los teclados de los jugadores conectados?
        foreach (var player in players)
        {
            if (player.HardwareId is null) continue; // jugador sin teclado

            if (player.DeviceId is not { } id)
            {
                waiting.Add(player);
                continue;
            }

            if (current.TryGetValue(id, out var hardwareId) && SameHardware(hardwareId, player.HardwareId))
            {
                used.Add(id);
            }
            else
            {
                changes.Add(new PlayerDeviceChange(player.Slot, PlayerDeviceChangeKind.Disconnected, id));
                waiting.Add(player with { DeviceId = null });
            }
        }

        // 2. ¿Algún jugador en espera puede recuperar su teclado sin ambigüedad?
        foreach (var group in waiting.GroupBy(p => p.HardwareId!, StringComparer.OrdinalIgnoreCase))
        {
            var candidates = currentDevices
                .Where(d => SameHardware(d.HardwareId, group.Key)
                            && !used.Contains(d.DeviceId)
                            && !WasPresent(previousDevices, d))
                .ToList();

            if (group.Count() == 1 && candidates.Count == 1)
            {
                var device = candidates[0];
                changes.Add(new PlayerDeviceChange(group.First().Slot, PlayerDeviceChangeKind.Reconnected, device.DeviceId));
                used.Add(device.DeviceId);
            }
        }

        return changes;
    }

    /// <summary>
    /// Números de teclado que estaban en <paramref name="previous"/> y ya no están en <paramref name="current"/>,
    /// o que ahora pertenecen a otro HardwareId (se desenchufó uno y otro ocupó su número).
    /// </summary>
    public static IReadOnlyList<int> RemovedDevices(IReadOnlyList<KeyboardDevice> previous, IReadOnlyList<KeyboardDevice> current)
    {
        var removed = new List<int>();
        foreach (var before in previous)
        {
            var stillThere = false;
            foreach (var now in current)
            {
                if (now.DeviceId == before.DeviceId && SameHardware(now.HardwareId, before.HardwareId))
                {
                    stillThere = true;
                    break;
                }
            }
            if (!stillThere) removed.Add(before.DeviceId);
        }
        return removed;
    }

    /// <summary>¿Cambió la lista de teclados? (para refrescar la UI solo cuando hace falta).</summary>
    public static bool SameDevices(IReadOnlyList<KeyboardDevice> a, IReadOnlyList<KeyboardDevice> b)
    {
        if (a.Count != b.Count) return false;
        for (var i = 0; i < a.Count; i++)
        {
            if (a[i].DeviceId != b[i].DeviceId || !SameHardware(a[i].HardwareId, b[i].HardwareId)) return false;
        }
        return true;
    }

    private static bool WasPresent(IReadOnlyList<KeyboardDevice> previous, KeyboardDevice device)
    {
        foreach (var p in previous)
        {
            if (p.DeviceId == device.DeviceId && SameHardware(p.HardwareId, device.HardwareId)) return true;
        }
        return false;
    }

    private static bool SameHardware(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
}
