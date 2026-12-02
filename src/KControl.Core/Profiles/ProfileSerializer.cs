using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using KControl.Core.IO;

namespace KControl.Core.Profiles;

/// <summary>Lee y escribe perfiles en JSON (System.Text.Json, incluido en .NET).</summary>
/// <remarks>
/// Pensado para que el archivo se pueda editar a mano: nombres en camelCase, enums como texto
/// ("DPadUp", no 0), se permiten comentarios <c>//</c> y comas finales, y las tildes se guardan tal cual.
/// </remarks>
public static class ProfileSerializer
{
    public static JsonSerializerOptions Options { get; } = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping, // "Guilty Gear – Jugador 1" en vez de "–"
        Converters = { new JsonStringEnumConverter(allowIntegerValues: false) },
    };

    public static string Serialize(Profile profile) => JsonSerializer.Serialize(profile, Options);

    /// <exception cref="ProfileFormatException">JSON mal formado o con valores imposibles de leer.</exception>
    public static Profile Deserialize(string json)
    {
        try
        {
            return JsonSerializer.Deserialize<Profile>(json, Options)
                ?? throw new ProfileFormatException("El archivo está vacío (null).");
        }
        catch (JsonException ex)
        {
            var where = ex.LineNumber is { } line ? $" (línea {line + 1}, {ex.Path})" : "";
            throw new ProfileFormatException($"JSON no válido{where}: {FirstLine(ex.Message)}", ex);
        }
    }

    public static Profile Load(string path) => Deserialize(File.ReadAllText(path));

    /// <summary>Guarda de forma atómica (ver <see cref="AtomicFile"/>): nunca queda un perfil a medio escribir.</summary>
    public static void Save(Profile profile, string path)
    {
        var json = Serialize(profile); // antes de tocar el disco: si falla, no queda nada a medias
        AtomicFile.WriteAllText(path, json);
    }

    private static string FirstLine(string message)
    {
        var end = message.IndexOf('\n');
        return end < 0 ? message : message[..end].TrimEnd();
    }
}

/// <summary>El archivo de perfil no se pudo leer como JSON.</summary>
public sealed class ProfileFormatException(string message, Exception? inner = null) : Exception(message, inner);
