using KControl.Core.Input;

namespace KControl.Core.Tests.Input;

public class KeyEventTests
{
    [Fact]
    public void KeyDown_HasNoUpFlag()
    {
        var e = new KeyEvent(DeviceId: 1, ScanCode: 0x1E, Flags: KeyFlags.None, Timestamp: 0);

        Assert.True(e.IsKeyDown);
        Assert.False(e.IsKeyUp);
    }

    [Fact]
    public void KeyUp_IsDetected_EvenWithExtendedFlag()
    {
        var e = new KeyEvent(DeviceId: 2, ScanCode: 0x4B, Flags: KeyFlags.E0 | KeyFlags.Up, Timestamp: 0);

        Assert.True(e.IsKeyUp);
        Assert.Equal(0xE04B, e.KeyCode);
    }

    [Fact]
    public void SameKey_OnDifferentKeyboards_HasSameKeyCode_ButDifferentDevice()
    {
        // La identidad de un mapeo será (DeviceId, KeyCode): misma tecla, distinto teclado = distinto jugador.
        var p1 = new KeyEvent(1, 0x1E, KeyFlags.None, 0);
        var p2 = new KeyEvent(2, 0x1E, KeyFlags.None, 0);

        Assert.Equal(p1.KeyCode, p2.KeyCode);
        Assert.NotEqual((p1.DeviceId, p1.KeyCode), (p2.DeviceId, p2.KeyCode));
    }
}
