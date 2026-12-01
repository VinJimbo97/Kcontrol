using KControl.Core.Input;

namespace KControl.Core.Tests.Input;

public class KeyBlockerTests
{
    private const ushort W = 0x11;
    private const ushort Up = 0x48; // con E0

    private static KeyEvent Down(int device, ushort scan, KeyFlags extra = KeyFlags.None) => new(device, scan, extra, 0);
    private static KeyEvent Release(int device, ushort scan, KeyFlags extra = KeyFlags.None) => new(device, scan, extra | KeyFlags.Up, 0);

    [Fact]
    public void BlocksOnlyTheSelectedKeyboard()
    {
        var blocker = new KeyBlocker();
        blocker.SetBlocked(2, true);

        Assert.Equal(InputDecision.Pass, blocker.Process(Down(1, W)));
        Assert.Equal(InputDecision.Block, blocker.Process(Down(2, W)));
        Assert.Equal(InputDecision.Pass, blocker.Process(Release(1, W)));
        Assert.Equal(InputDecision.Block, blocker.Process(Release(2, W)));
    }

    [Fact]
    public void Disabled_PassesEverything()
    {
        var blocker = new KeyBlocker { Enabled = false };
        blocker.SetBlocked(2, true);

        Assert.Equal(InputDecision.Pass, blocker.Process(Down(2, W)));
    }

    [Fact]
    public void BlockingEnabledWhileKeyHeld_ReleaseStillPasses_NoStuckKey()
    {
        var blocker = new KeyBlocker();
        Assert.Equal(InputDecision.Pass, blocker.Process(Down(2, W)));   // Windows ve "presionó W"

        blocker.SetBlocked(2, true);

        Assert.Equal(InputDecision.Pass, blocker.Process(Down(2, W)));   // auto-repetición: igual que antes
        Assert.Equal(InputDecision.Pass, blocker.Process(Release(2, W))); // Windows DEBE ver "soltó W"
        Assert.Equal(InputDecision.Block, blocker.Process(Down(2, W)));  // la siguiente pulsación ya se bloquea
    }

    [Fact]
    public void PanicWhileKeyHeld_ReleaseStaysBlocked_ConsistentPair()
    {
        var blocker = new KeyBlocker();
        blocker.SetBlocked(2, true);
        Assert.Equal(InputDecision.Block, blocker.Process(Down(2, W)));

        blocker.Enabled = false; // pánico

        Assert.Equal(InputDecision.Block, blocker.Process(Release(2, W))); // Windows nunca vio la pulsación
        Assert.Equal(InputDecision.Pass, blocker.Process(Down(2, W)));
    }

    [Fact]
    public void ReleaseWithoutSeenPress_Passes()
    {
        var blocker = new KeyBlocker();
        blocker.SetBlocked(2, true);

        Assert.Equal(InputDecision.Pass, blocker.Process(Release(2, W)));
    }

    [Fact]
    public void ExtendedAndNormalKeysAreTrackedSeparately()
    {
        var blocker = new KeyBlocker();
        Assert.Equal(InputDecision.Pass, blocker.Process(Down(2, Up, KeyFlags.E0))); // flecha arriba pulsada

        blocker.SetBlocked(2, true);

        Assert.Equal(InputDecision.Block, blocker.Process(Down(2, Up)));              // Numpad8: tecla distinta
        Assert.Equal(InputDecision.Pass, blocker.Process(Release(2, Up, KeyFlags.E0)));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(99)]
    public void UnknownDevice_Passes(int device)
    {
        var blocker = new KeyBlocker(maxDeviceId: 10);

        Assert.Equal(InputDecision.Pass, blocker.Process(Down(device, W)));
    }
}
