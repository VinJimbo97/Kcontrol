namespace KControl.Core.Output;

/// <summary>
/// Conjunto de botones pulsados, guardado como bits (1 bit por <see cref="ControllerButton"/>).
/// Es un struct de 4 bytes: copiarlo o compararlo no cuesta nada ni crea basura.
/// </summary>
public readonly record struct ControllerButtonSet(uint Bits)
{
    public static ControllerButtonSet Empty => default;

    public bool Contains(ControllerButton button) => (Bits & Mask(button)) != 0;

    public ControllerButtonSet With(ControllerButton button, bool pressed) =>
        new(pressed ? Bits | Mask(button) : Bits & ~Mask(button));

    public bool IsEmpty => Bits == 0;

    /// <summary>"DPadLeft+A" o "—" si no hay nada. Crea un string: usar solo fuera del hilo de input.</summary>
    public override string ToString()
    {
        if (Bits == 0) return "—";
        var names = new List<string>();
        foreach (var button in Enum.GetValues<ControllerButton>())
        {
            if (Contains(button)) names.Add(button.ToString());
        }
        return string.Join("+", names);
    }

    private static uint Mask(ControllerButton button) => 1u << (int)button;
}
