namespace KControl.Core.Input;

/// <summary>
/// Convierte scan codes en un código de tecla único y en nombres legibles.
/// </summary>
/// <remarks>
/// <para>
/// El código de tecla combina el scan code con su prefijo, con la notación habitual de Windows:
/// <c>0x001E</c> = A, <c>0xE048</c> = Flecha arriba (E0 + 48), <c>0xE11D</c> = Pausa (E1 + 1D).
/// Es el valor que usaremos como clave en los diccionarios de mapeo (Fase 4).
/// </para>
/// <para>
/// Ojo: los scan codes son <b>posiciones físicas</b>, no letras. El scan code 0x1E es
/// "la tecla donde está la A en un teclado QWERTY", sin importar el idioma
/// configurado en Windows. Para un mando eso es justo lo que queremos.
/// </para>
/// </remarks>
public static class KeyCodes
{
    private const ushort E0Prefix = 0xE000;
    private const ushort E1Prefix = 0xE100;

    /// <summary>Cantidad de teclas distintas posibles: 3 bancos (sin prefijo, E0, E1) × 256.</summary>
    public const int DenseIndexCount = 3 * 256;

    /// <summary>Teclas "FakeShift": no son teclas físicas, nunca se pueden asignar a un botón.</summary>
    public const ushort FakeShiftLeft = 0xE02A;
    public const ushort FakeShiftRight = 0xE036;

    // Tablas precalculadas: buscar un nombre es solo indexar un array (sin crear objetos).
    private static readonly string?[] NormalNames = BuildNormalNames();
    private static readonly string?[] ExtendedNames = BuildExtendedNames();
    private static readonly Dictionary<string, ushort> CodesByName = BuildCodesByName();

    /// <summary>
    /// Convierte un código de tecla en un índice compacto 0–767, para usarlo en arrays
    /// precalculados en vez de diccionarios (más rápido y sin asignaciones).
    /// </summary>
    public static int ToDenseIndex(ushort keyCode)
    {
        var bank = (keyCode >> 8) switch
        {
            0xE0 => 1,
            0xE1 => 2,
            _ => 0,
        };
        return bank * 256 + (keyCode & 0xFF);
    }

    public static bool IsFakeShift(ushort keyCode) => keyCode is FakeShiftLeft or FakeShiftRight;

    /// <summary>
    /// Lo contrario de <see cref="GetName"/>: "W" → 0x0011, "up" → 0xE048 (sin distinguir
    /// mayúsculas). También acepta el código en hexadecimal: "0xE048".
    /// </summary>
    public static bool TryParse(string? text, out ushort keyCode)
    {
        keyCode = 0;
        if (string.IsNullOrWhiteSpace(text)) return false;

        var trimmed = text.Trim();
        if (CodesByName.TryGetValue(trimmed, out keyCode)) return true;

        if (trimmed.StartsWith("0x", StringComparison.OrdinalIgnoreCase)
            && ushort.TryParse(trimmed.AsSpan(2), System.Globalization.NumberStyles.HexNumber, null, out var hex)
            && (hex >> 8) is 0x00 or 0xE0 or 0xE1)
        {
            keyCode = hex;
            return true;
        }

        return false;
    }

    private static Dictionary<string, ushort> BuildCodesByName()
    {
        var map = new Dictionary<string, ushort>(StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < 256; i++)
        {
            if (NormalNames[i] is { } normal) map.TryAdd(normal, (ushort)i);
            if (ExtendedNames[i] is { } extended) map.TryAdd(extended, (ushort)(E0Prefix | i));
        }
        map.TryAdd("Pause", 0xE11D);
        return map;
    }

    public static ushort FromScanCode(ushort scanCode, KeyFlags flags)
    {
        var code = (ushort)(scanCode & 0xFF);
        if ((flags & KeyFlags.E1) != 0) return (ushort)(E1Prefix | code);
        if ((flags & KeyFlags.E0) != 0) return (ushort)(E0Prefix | code);
        return code;
    }

    /// <summary>Nombre legible de la tecla, p. ej. "A", "Up", "Numpad8". Si no se conoce, su código en hex.</summary>
    public static string GetName(ushort keyCode)
    {
        var scan = keyCode & 0xFF;
        string? name = (keyCode & 0xFF00) switch
        {
            0 => NormalNames[scan],
            E0Prefix => ExtendedNames[scan],
            E1Prefix when scan == 0x1D => "Pause",
            _ => null,
        };
        return name ?? $"0x{keyCode:X4}";
    }

    private static string?[] BuildNormalNames()
    {
        var n = new string?[256];
        n[0x01] = "Esc";
        n[0x02] = "1"; n[0x03] = "2"; n[0x04] = "3"; n[0x05] = "4"; n[0x06] = "5";
        n[0x07] = "6"; n[0x08] = "7"; n[0x09] = "8"; n[0x0A] = "9"; n[0x0B] = "0";
        n[0x0C] = "Minus"; n[0x0D] = "Equals"; n[0x0E] = "Backspace"; n[0x0F] = "Tab";
        n[0x10] = "Q"; n[0x11] = "W"; n[0x12] = "E"; n[0x13] = "R"; n[0x14] = "T";
        n[0x15] = "Y"; n[0x16] = "U"; n[0x17] = "I"; n[0x18] = "O"; n[0x19] = "P";
        n[0x1A] = "LeftBracket"; n[0x1B] = "RightBracket"; n[0x1C] = "Enter"; n[0x1D] = "LeftCtrl";
        n[0x1E] = "A"; n[0x1F] = "S"; n[0x20] = "D"; n[0x21] = "F"; n[0x22] = "G";
        n[0x23] = "H"; n[0x24] = "J"; n[0x25] = "K"; n[0x26] = "L";
        n[0x27] = "Semicolon"; n[0x28] = "Quote"; n[0x29] = "Backtick"; n[0x2A] = "LeftShift"; n[0x2B] = "Backslash";
        n[0x2C] = "Z"; n[0x2D] = "X"; n[0x2E] = "C"; n[0x2F] = "V"; n[0x30] = "B";
        n[0x31] = "N"; n[0x32] = "M"; n[0x33] = "Comma"; n[0x34] = "Period"; n[0x35] = "Slash";
        n[0x36] = "RightShift"; n[0x37] = "NumpadMultiply"; n[0x38] = "LeftAlt"; n[0x39] = "Space"; n[0x3A] = "CapsLock";
        for (var i = 0; i < 10; i++) n[0x3B + i] = $"F{i + 1}";
        n[0x45] = "NumLock"; n[0x46] = "ScrollLock";
        n[0x47] = "Numpad7"; n[0x48] = "Numpad8"; n[0x49] = "Numpad9"; n[0x4A] = "NumpadMinus";
        n[0x4B] = "Numpad4"; n[0x4C] = "Numpad5"; n[0x4D] = "Numpad6"; n[0x4E] = "NumpadPlus";
        n[0x4F] = "Numpad1"; n[0x50] = "Numpad2"; n[0x51] = "Numpad3"; n[0x52] = "Numpad0"; n[0x53] = "NumpadDecimal";
        n[0x56] = "IntlBackslash"; // la tecla "< >" de los teclados españoles/europeos
        n[0x57] = "F11"; n[0x58] = "F12";
        return n;
    }

    private static string?[] BuildExtendedNames()
    {
        var n = new string?[256];
        // "Shift falso": herencia de los teclados de los 80. Algunas teclas (PrintScreen, y flechas/Insert/Supr
        // cuando hay Shift o NumLock) lo envían antes de su código real. No es una tecla física: habrá que
        // ignorarlo al mapear.
        n[0x2A] = "FakeShift"; n[0x36] = "FakeShift";
        n[0x1C] = "NumpadEnter"; n[0x1D] = "RightCtrl"; n[0x35] = "NumpadDivide";
        n[0x37] = "PrintScreen"; n[0x38] = "RightAlt";
        n[0x47] = "Home"; n[0x48] = "Up"; n[0x49] = "PageUp";
        n[0x4B] = "Left"; n[0x4D] = "Right";
        n[0x4F] = "End"; n[0x50] = "Down"; n[0x51] = "PageDown";
        n[0x52] = "Insert"; n[0x53] = "Delete";
        n[0x5B] = "LeftWin"; n[0x5C] = "RightWin"; n[0x5D] = "Menu";
        return n;
    }
}
