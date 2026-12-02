using KControl.Core.Input;
using KControl.Core.Output;
using KControl.Core.Profiles;

namespace KControl.Core.Mapping;

/// <summary>
/// Un <see cref="Profile"/> ya validado y convertido a tablas listas para el camino caliente.
/// </summary>
/// <remarks>
/// El perfil guarda las teclas como texto ("W"); buscar texto en cada pulsación sería lento.
/// Al compilarlo creamos un array de 768 posiciones (una por tecla posible) donde cada posición
/// dice qué botón activa (-1 = ninguno). En el hilo de input buscar un botón es solo
/// <c>array[índice]</c>: sin diccionarios, sin strings, sin asignaciones.
/// Es inmutable: se puede compartir entre varios teclados.
/// </remarks>
public sealed class CompiledProfile
{
    private readonly sbyte[] _buttonByKey;

    private CompiledProfile(Profile source, sbyte[] buttonByKey, ushort[] shortcutModifiers)
    {
        Name = source.Name;
        HorizontalSocd = source.Socd.Horizontal;
        VerticalSocd = source.Socd.Vertical;
        DirectionsOutput = source.DirectionsOutput;
        _buttonByKey = buttonByKey;
        ShortcutModifiers = shortcutModifiers;
    }

    public string Name { get; }

    public SocdMode HorizontalSocd { get; }

    public SocdMode VerticalSocd { get; }

    public DirectionsOutput DirectionsOutput { get; }

    /// <summary>Teclas que en ESTE perfil funcionan como modificador de atajos de Windows.</summary>
    public IReadOnlyList<ushort> ShortcutModifiers { get; }

    /// <exception cref="ProfileValidationException">Si el perfil tiene errores.</exception>
    public static CompiledProfile Compile(Profile profile)
    {
        var errors = ProfileValidator.Validate(profile);
        if (errors.Count > 0) throw new ProfileValidationException(profile?.Name ?? "", errors);

        var table = new sbyte[KeyCodes.DenseIndexCount];
        Array.Fill(table, (sbyte)-1);

        foreach (var binding in profile.Bindings)
        {
            KeyCodes.TryParse(binding.Key, out var code); // ya validado
            table[KeyCodes.ToDenseIndex(code)] = (sbyte)binding.Button;
        }

        // Los modificadores de atajos son Ctrl/Alt/Win... salvo los que el perfil usa como botón.
        var modifiers = new List<ushort>();
        if (profile.AllowWindowsShortcuts)
        {
            foreach (var key in KeyBlocker.DefaultShortcutModifiers)
            {
                if (table[KeyCodes.ToDenseIndex(key)] < 0) modifiers.Add(key);
            }
        }

        return new CompiledProfile(profile, table, modifiers.ToArray());
    }

    public bool TryGetButton(ushort keyCode, out ControllerButton button)
    {
        var value = _buttonByKey[KeyCodes.ToDenseIndex(keyCode)];
        button = (ControllerButton)value;
        return value >= 0;
    }
}
