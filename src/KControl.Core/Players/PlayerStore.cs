using System.Text.Json;
using KControl.Core.IO;
using KControl.Core.Profiles;

namespace KControl.Core.Players;

/// <summary>Lee y escribe <c>players.json</c>: los jugadores de la última sesión.</summary>
public static class PlayerStore
{
    private sealed class PlayersFile
    {
        public List<SavedPlayer>? Players { get; set; }
    }

    public static string Serialize(IEnumerable<SavedPlayer> players) =>
        JsonSerializer.Serialize(new PlayersFile { Players = players.OrderBy(p => p.Slot).ToList() }, ProfileSerializer.Options);

    /// <summary>
    /// Lee la lista. Las entradas incompletas (sin HardwareId o sin archivo) se descartan; si un jugador
    /// aparece dos veces, vale la primera.
    /// </summary>
    /// <exception cref="FormatException">JSON mal formado.</exception>
    public static IReadOnlyList<SavedPlayer> Deserialize(string json)
    {
        PlayersFile? file;
        try
        {
            file = JsonSerializer.Deserialize<PlayersFile>(json, ProfileSerializer.Options);
        }
        catch (JsonException ex)
        {
            throw new FormatException($"players.json no válido: {ex.Message}", ex);
        }

        var result = new List<SavedPlayer>();
        foreach (var player in file?.Players ?? [])
        {
            if (player is null || string.IsNullOrWhiteSpace(player.HardwareId) || string.IsNullOrWhiteSpace(player.ProfileFile)) continue;
            if (result.Any(p => p.Slot == player.Slot)) continue;
            result.Add(player);
        }
        return result;
    }

    /// <summary>Lista vacía si el archivo no existe.</summary>
    /// <exception cref="FormatException">JSON mal formado.</exception>
    public static IReadOnlyList<SavedPlayer> Load(string path) =>
        File.Exists(path) ? Deserialize(File.ReadAllText(path)) : [];

    /// <summary>Guarda de forma atómica (ver <see cref="AtomicFile"/>).</summary>
    public static void Save(string path, IEnumerable<SavedPlayer> players) =>
        AtomicFile.WriteAllText(path, Serialize(players));
}
