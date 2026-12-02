using KControl.Core.Input;
using KControl.Core.Output;

namespace KControl.Core.Profiles;

/// <summary>
/// Valida un perfil por dentro. Nunca compara con otros perfiles: que dos perfiles usen las
/// mismas teclas es justo lo normal (cada uno en su teclado).
/// </summary>
public static class ProfileValidator
{
    /// <summary>Devuelve la lista de errores (vacía si el perfil es válido). Mensajes para el usuario.</summary>
    public static IReadOnlyList<string> Validate(Profile? profile)
    {
        var errors = new List<string>();
        if (profile is null)
        {
            errors.Add("El perfil está vacío.");
            return errors;
        }

        if (string.IsNullOrWhiteSpace(profile.Name))
        {
            errors.Add("El perfil no tiene nombre.");
        }

        if (profile.Socd is null)
        {
            errors.Add("Falta la configuración de SOCD (\"socd\").");
        }
        else
        {
            if (!Enum.IsDefined(profile.Socd.Horizontal)) errors.Add("SOCD horizontal no válido.");
            if (!Enum.IsDefined(profile.Socd.Vertical)) errors.Add("SOCD vertical no válido.");
        }

        if (!Enum.IsDefined(profile.DirectionsOutput))
        {
            errors.Add("Salida de direcciones no válida (\"directionsOutput\": DPad, LeftStick o Both).");
        }

        if (profile.Bindings is null || profile.Bindings.Count == 0)
        {
            errors.Add("El perfil no tiene teclas asignadas.");
            return errors;
        }

        // tecla → (nombre como se escribió, botones a los que se asignó)
        var seen = new Dictionary<ushort, (string FirstName, List<ControllerButton> Buttons)>();

        for (var i = 0; i < profile.Bindings.Count; i++)
        {
            var binding = profile.Bindings[i];
            var where = $"Asignación #{i + 1}";

            if (binding is null)
            {
                errors.Add($"{where}: está vacía.");
                continue;
            }

            if (!Enum.IsDefined(binding.Button))
            {
                errors.Add($"{where}: botón no válido ({(int)binding.Button}).");
                continue;
            }

            if (string.IsNullOrWhiteSpace(binding.Key))
            {
                errors.Add($"{where}: falta la tecla.");
                continue;
            }

            if (!KeyCodes.TryParse(binding.Key, out var code))
            {
                errors.Add($"{where}: tecla desconocida \"{binding.Key}\".");
                continue;
            }

            if (KeyCodes.IsFakeShift(code))
            {
                errors.Add($"{where}: \"{binding.Key}\" no es una tecla física (lo envía Windows junto a otras teclas).");
                continue;
            }

            if (seen.TryGetValue(code, out var previous))
            {
                previous.Buttons.Add(binding.Button);
            }
            else
            {
                seen[code] = (binding.Key, [binding.Button]);
            }
        }

        foreach (var (code, entry) in seen)
        {
            if (entry.Buttons.Count > 1)
            {
                errors.Add(
                    $"La tecla \"{KeyCodes.GetName(code)}\" está asignada {entry.Buttons.Count} veces " +
                    $"({string.Join(", ", entry.Buttons)}). Cada tecla solo puede tener un botón dentro del perfil.");
            }
        }

        return errors;
    }
}

/// <summary>Se intentó usar un perfil con errores.</summary>
public sealed class ProfileValidationException(string profileName, IReadOnlyList<string> errors)
    : Exception($"El perfil \"{profileName}\" no es válido:\n- {string.Join("\n- ", errors)}")
{
    public IReadOnlyList<string> Errors { get; } = errors;
}
