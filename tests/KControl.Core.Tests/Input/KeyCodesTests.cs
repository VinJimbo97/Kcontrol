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
    [InlineData(0x007F, "0x007F")]
    [InlineData(0xE07F, "0xE07F")]
    [InlineData(0xE145, "0xE145")]
    public void GetName_UnknownKeys_ReturnHex(ushort keyCode, string expected)
    {
        Assert.Equal(expected, KeyCodes.GetName(keyCode));
    }
}
