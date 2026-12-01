using KControl.Core.Input;

namespace KControl.Core.Tests.Input;

public class PanicKeyDetectorTests
{
    private const ushort Ctrl = 0x1D;
    private const ushort Alt = 0x38;
    private const ushort Esc = 0x01;

    private static KeyEvent Down(int device, ushort scan, KeyFlags extra = KeyFlags.None) => new(device, scan, extra, 0);
    private static KeyEvent Release(int device, ushort scan, KeyFlags extra = KeyFlags.None) => new(device, scan, extra | KeyFlags.Up, 0);

    [Fact]
    public void CtrlAltEsc_OnSameKeyboard_Triggers()
    {
        var panic = new PanicKeyDetector();

        Assert.False(panic.Process(Down(1, Ctrl)));
        Assert.False(panic.Process(Down(1, Alt)));
        Assert.True(panic.Process(Down(1, Esc)));
    }

    [Fact]
    public void RightSideModifiers_AlsoWork()
    {
        var panic = new PanicKeyDetector();

        panic.Process(Down(3, Ctrl, KeyFlags.E0));
        panic.Process(Down(3, Alt, KeyFlags.E0));

        Assert.True(panic.Process(Down(3, Esc)));
    }

    [Fact]
    public void EscAlone_DoesNotTrigger()
    {
        Assert.False(new PanicKeyDetector().Process(Down(1, Esc)));
    }

    [Fact]
    public void ModifiersOnDifferentKeyboards_DoNotTrigger()
    {
        var panic = new PanicKeyDetector();

        panic.Process(Down(1, Ctrl));
        panic.Process(Down(2, Alt));

        Assert.False(panic.Process(Down(2, Esc)));
        Assert.False(panic.Process(Down(1, Esc)));
    }

    [Fact]
    public void ReleasedModifier_NoLongerCounts()
    {
        var panic = new PanicKeyDetector();

        panic.Process(Down(1, Ctrl));
        panic.Process(Down(1, Alt));
        panic.Process(Release(1, Ctrl));

        Assert.False(panic.Process(Down(1, Esc)));
    }

    [Fact]
    public void EscRelease_DoesNotTrigger()
    {
        var panic = new PanicKeyDetector();

        panic.Process(Down(1, Ctrl));
        panic.Process(Down(1, Alt));

        Assert.False(panic.Process(Release(1, Esc)));
    }
}
