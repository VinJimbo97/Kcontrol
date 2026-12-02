using KControl.Core.Input;

namespace KControl.Core.Players;

/// <summary>
/// Decide qué jugadores de la última sesión se pueden reasignar solos al arrancar. Lógica pura (sin drivers).
/// </summary>
/// <remarks>
/// Igual que en <see cref="DeviceReconciler"/>, solo si no hay dudas: un HardwareId que hoy tiene exactamente
/// UN teclado conectado y que guardó exactamente UN jugador. Dos teclados del mismo modelo (mismo HardwareId)
/// no se pueden distinguir de forma fiable entre reinicios: esos jugadores se asignan a mano ("pulsa una tecla").
/// </remarks>
public static class PlayerRestorer
{
    /// <param name="saved">Lo guardado en players.json.</param>
    /// <param name="devices">Teclados conectados ahora.</param>
    /// <param name="maxPlayers">Jugadores posibles (los slots fuera de rango se ignoran).</param>
    /// <param name="profileExists">¿Existe (y es válido) ese archivo de perfil? Si no, el jugador no se restaura.</param>
    public static IReadOnlyList<PlayerRestore> Resolve(
        IReadOnlyList<SavedPlayer> saved,
        IReadOnlyList<KeyboardDevice> devices,
        int maxPlayers,
        Func<string, bool> profileExists)
    {
        var result = new List<PlayerRestore>();
        foreach (var player in saved)
        {
            if (player.Slot < 0 || player.Slot >= maxPlayers) continue;
            if (!profileExists(player.ProfileFile)) continue;
            if (Count(saved, player.HardwareId) != 1) continue;

            KeyboardDevice? match = null;
            var matches = 0;
            foreach (var device in devices)
            {
                if (!SameHardware(device.HardwareId, player.HardwareId)) continue;
                match = device;
                matches++;
            }
            if (matches != 1) continue;

            result.Add(new PlayerRestore(player.Slot, match!.DeviceId, player.ProfileFile));
        }
        return result;
    }

    /// <summary>
    /// Lo que hay que guardar: los jugadores de ahora, más los guardados que no se pudieron restaurar (su
    /// teclado no estaba enchufado, por ejemplo) mientras nadie haya ocupado su slot ni su teclado.
    /// Así desenchufar un teclado antes de abrir la app no hace olvidar a su jugador.
    /// </summary>
    public static IReadOnlyList<SavedPlayer> Merge(IReadOnlyList<SavedPlayer> current, IReadOnlyList<SavedPlayer> unrestored)
    {
        var result = new List<SavedPlayer>(current);
        foreach (var old in unrestored)
        {
            if (result.Any(p => p.Slot == old.Slot || SameHardware(p.HardwareId, old.HardwareId))) continue;
            result.Add(old);
        }
        result.Sort((a, b) => a.Slot.CompareTo(b.Slot));
        return result;
    }

    private static int Count(IReadOnlyList<SavedPlayer> saved, string hardwareId)
    {
        var count = 0;
        foreach (var p in saved)
        {
            if (SameHardware(p.HardwareId, hardwareId)) count++;
        }
        return count;
    }

    private static bool SameHardware(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
}
