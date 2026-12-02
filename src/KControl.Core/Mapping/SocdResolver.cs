using KControl.Core.Profiles;

namespace KControl.Core.Mapping;

/// <summary>Las dos direcciones de un eje. Horizontal: Negative = izquierda. Vertical: Negative = abajo.</summary>
public enum AxisDirection : sbyte
{
    None = 0,
    Negative = -1,
    Positive = 1,
}

/// <summary>
/// Estado de un eje (izquierda/derecha o abajo/arriba) para resolver SOCD.
/// </summary>
/// <remarks>
/// Guarda CUÁNTAS teclas mantienen cada dirección (un perfil puede asignar dos teclas a
/// "izquierda") y cuál fue la última pulsada. Es un struct mutable: se usa por <c>ref</c>.
/// </remarks>
public struct AxisState
{
    public int NegativeHeld;
    public int PositiveHeld;
    public AxisDirection LastPressed;

    public void Update(AxisDirection direction, bool pressed)
    {
        ref var counter = ref direction == AxisDirection.Negative ? ref NegativeHeld : ref PositiveHeld;
        if (pressed)
        {
            counter++;
            LastPressed = direction;
        }
        else if (counter > 0)
        {
            counter--;
        }
    }

    public readonly (bool Negative, bool Positive) Resolve(SocdMode mode) =>
        SocdResolver.Resolve(NegativeHeld > 0, PositiveHeld > 0, LastPressed, mode);
}

/// <summary>Regla SOCD pura (sin estado): fácil de testear.</summary>
public static class SocdResolver
{
    public static (bool Negative, bool Positive) Resolve(
        bool negativeHeld, bool positiveHeld, AxisDirection lastPressed, SocdMode mode)
    {
        if (!(negativeHeld && positiveHeld)) return (negativeHeld, positiveHeld);

        return mode switch
        {
            SocdMode.LastWins => lastPressed == AxisDirection.Negative ? (true, false) : (false, true),
            SocdMode.NegativePriority => (true, false),
            SocdMode.PositivePriority => (false, true),
            _ => (false, false), // Neutral
        };
    }
}
