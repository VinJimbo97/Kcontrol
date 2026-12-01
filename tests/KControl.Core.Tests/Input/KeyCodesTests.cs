using KControl.Core.Input;

namespace KControl.Core.Tests.Input;

public class KeyCodesTests
{
    [Theory]
    [InlineData(0x1E, KeyFlags.None, 0x001E)]
    [InlineData(0x1E, KeyFlags.Up, 0x001E)]          // soltar no cambia la identidad de la tecla
    [InlineData(0x48, KeyFlags.E0, 0xE048)]          // flecha arriba
    [InlineData(0x48, KeyFlags.E0 | KeyFlags.Up, 0xE048)]
    [InlineData(0x1D, KeyFlags.E1, 0xE11D)]          // pausa
    public void FromScanCode_CombinesPrefix(ushort scanCode, KeyFlags flags, ushort expected)
    {
        Assert.Equal(expected, KeyCodes.FromScanCode(scanCode, flags));
    }

    [Fact]
    public void ArrowUp_And_Numpad8_AreDifferentKeys()
    {
        var arrowUp = KeyCodes.FromScanCode(0x48, KeyFlags.E0);
        var numpad8 = KeyCodes.FromScanCode(0x48, KeyFlags.None);

        Assert.NotEqual(arrowUp, numpad8);
        Assert.Equal("Up", KeyCodes.GetName(arrowUp));
        Assert.Equal("Numpad8", KeyCodes.GetName(numpad8));
    }

    [Theory]
    [InlineData(0x0011, "W")]
    [InlineData(0x001E, "A")]
    [InlineData(0x001F, "S")]
    [InlineData(0x0020, "D")]
    [InlineData(0x0039, "Space")]
    [InlineData(0x003B, "F1")]
    [InlineData(0x0044, "F10")]
    [InlineData(0x0058, "F12")]
    [InlineData(0xE01D, "RightCtrl")]
    [InlineData(0xE11D, "Pause")]
    [InlineData(0xE037, "PrintScreen")]
    [InlineData(0xE02A, "FakeShift")]   // lo que envía PrintScreen antes de su código real
    public void GetName_KnownKeys(ushort keyCode, string expected)
    {
        Assert.Equal(expected, KeyCodes.GetName(keyCode));
    }

    [Theory]
    [InlineData("W", 0x0011)]
    [InlineData("w", 0x0011)]          // sin distinguir mayúsculas
    [InlineData(" Up ", 0xE048)]
    [InlineData("Numpad8", 0x0048)]
    [InlineData("Pause", 0xE11D)]
    [InlineData("F12", 0x0058)]
    [InlineData("0xE048", 0xE048)]     // código en hex
    [InlineData("0x1e", 0x001E)]
    public void TryParse_ValidNames(string text, ushort expected)
    {
        Assert.True(KeyCodes.TryParse(text, out var code));
        Assert.Equal(expected, code);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("Ñ")]          // la Ñ es "Semicolon" (posición física), no un nombre
    [InlineData("Arriba")]
    [InlineData("0xZZ")]
    [InlineData("0x5048")]     // prefijo inexistente
    public void TryParse_InvalidNames(string? text)
    {
        Assert.False(KeyCodes.TryParse(text, out _));
    }

    [Fact]
    public void TryParse_IsInverseOfGetName_ForAllNamedKeys()
    {
        for (var bank = 0; bank < 3; bank++)
        {
            for (var scan = 0; scan < 256; scan++)
            {
                var code = (ushort)((bank switch { 1 => 0xE000, 2 => 0xE100, _ => 0 }) | scan);
                var name = KeyCodes.GetName(code);
                if (name.StartsWith("0x") || name == "FakeShift") continue;

                Assert.True(KeyCodes.TryParse(name, out var parsed), name);
                Assert.Equal(code, parsed);
            }
        }
    }

    [Fact]
    public void DenseIndex_IsUniqueAndInRange()
    {
        var seen = new HashSet<int>();
        foreach (var prefix in new ushort[] { 0, 0xE000, 0xE100 })
        {
            for (var scan = 0; scan < 256; scan++)
            {
                var index = KeyCodes.ToDenseIndex((ushort)(prefix | scan));
                Assert.InRange(index, 0, KeyCodes.DenseIndexCount - 1);
                Assert.True(seen.Add(index));
            }
        }
    }

    [Theory]
    [InlineData(0x007F, "0x007F")]
    [InlineData(0xE07F, "0xE07F")]
    [InlineData(0xE145, "0xE145")]
    public void GetName_UnknownKeys_ReturnHex(ushort keyCode, string expected)
    {
        Assert.Equal(expected, KeyCodes.GetName(keyCode));
    }
}
