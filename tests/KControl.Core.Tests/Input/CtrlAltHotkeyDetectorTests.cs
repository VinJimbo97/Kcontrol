using KControl.Core.Input;

namespace KControl.Core.Tests.Input;

public class CtrlAltHotkeyDetectorTests
{
    private const ushort Ctrl = 0x1D;
    private const ushort Alt = 0x38;
    private const ushort Esc = 0x01;

    private static KeyEvent Down(int device, ushort scan, KeyFlags extra = KeyFlags.None) => new(device, scan, extra, 0);
    private static KeyEvent Release(int device, ushort scan, KeyFlags extra = KeyFlags.None) => new(device, scan, extra | KeyFlags.Up, 0);

    [Fact]
    public void CtrlAltEsc_OnSameKeyboard_Triggers()
    {
        var panic = new CtrlAltHotkeyDetector(CtrlAltHotkeyDetector.Esc);

        Assert.False(panic.Process(Down(1, Ctrl)));
        Assert.False(panic.Process(Down(1, Alt)));
        Assert.True(panic.Process(Down(1, Esc)));
    }

    [Fact]
    public void RightSideModifiers_AlsoWork()
    {
        var panic = new CtrlAltHotkeyDetector(CtrlAltHotkeyDetector.Esc);

        panic.Process(Down(3, Ctrl, KeyFlags.E0));
        panic.Process(Down(3, Alt, KeyFlags.E0));

        Assert.True(panic.Process(Down(3, Esc)));
    }

    [Fact]
    public void EscAlone_DoesNotTrigger()
    {
        Assert.False(new CtrlAltHotkeyDetector(CtrlAltHotkeyDetector.Esc).Process(Down(1, Esc)));
    }

    [Fact]
    public void ModifiersOnDifferentKeyboards_DoNotTrigger()
    {
        var panic = new CtrlAltHotkeyDetector(CtrlAltHotkeyDetector.Esc);

        panic.Process(Down(1, Ctrl));
        panic.Process(Down(2, Alt));

        Assert.False(panic.Process(Down(2, Esc)));
        Assert.False(panic.Process(Down(1, Esc)));
    }

    [Fact]
    public void ReleasedModifier_NoLongerCounts()
    {
        var panic = new CtrlAltHotkeyDetector(CtrlAltHotkeyDetector.Esc);

        panic.Process(Down(1, Ctrl));
        panic.Process(Down(1, Alt));
        panic.Process(Release(1, Ctrl));

        Assert.False(panic.Process(Down(1, Esc)));
    }

    [Fact]
    public void EscRelease_DoesNotTrigger()
    {
        var panic = new CtrlAltHotkeyDetector(CtrlAltHotkeyDetector.Esc);

        panic.Process(Down(1, Ctrl));
        panic.Process(Down(1, Alt));

        Assert.False(panic.Process(Release(1, Esc)));
    }

    [Fact]
    public void OtherTriggerKey_OnlyReactsToThatKey()
    {
        var toggle = new CtrlAltHotkeyDetector(CtrlAltHotkeyDetector.F12);

        toggle.Process(Down(1, Ctrl));
        toggle.Process(Down(1, Alt));

        Assert.False(toggle.Process(Down(1, Esc)));
        Assert.True(toggle.Process(Down(1, CtrlAltHotkeyDetector.F12)));
        Assert.Equal("Ctrl + Alt + F12", toggle.Description);
    }
}
