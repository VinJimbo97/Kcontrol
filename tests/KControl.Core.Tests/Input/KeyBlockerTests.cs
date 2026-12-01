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

    // ---------- Atajos de Windows ----------

    private const ushort Alt = 0x38;
    private const ushort Ctrl = 0x1D;
    private const ushort Win = 0x5B; // con E0
    private const ushort Tab = 0x0F;
    private const ushort F4 = 0x3E;
    private const ushort D = 0x20;

    [Fact]
    public void AltF4_OnBlockedKeyboard_ReachesWindows()
    {
        var blocker = new KeyBlocker();
        blocker.SetBlocked(2, true);

        Assert.Equal(InputDecision.Pass, blocker.Process(Down(2, Alt)));
        Assert.Equal(InputDecision.Pass, blocker.Process(Down(2, F4)));
        Assert.Equal(InputDecision.Pass, blocker.Process(Release(2, F4)));
        Assert.Equal(InputDecision.Pass, blocker.Process(Release(2, Alt)));
    }

    [Fact]
    public void AltTab_RepeatedTab_AllReachWindows()
    {
        var blocker = new KeyBlocker();
        blocker.SetBlocked(2, true);

        blocker.Process(Down(2, Alt));
        for (var i = 0; i < 3; i++)
        {
            Assert.Equal(InputDecision.Pass, blocker.Process(Down(2, Tab)));
            Assert.Equal(InputDecision.Pass, blocker.Process(Release(2, Tab)));
        }
    }

    [Fact]
    public void WinD_OnBlockedKeyboard_ReachesWindows()
    {
        var blocker = new KeyBlocker();
        blocker.SetBlocked(2, true);

        Assert.Equal(InputDecision.Pass, blocker.Process(Down(2, Win, KeyFlags.E0)));
        Assert.Equal(InputDecision.Pass, blocker.Process(Down(2, D)));
    }

    [Fact]
    public void AfterModifierReleased_KeyboardIsBlockedAgain()
    {
        var blocker = new KeyBlocker();
        blocker.SetBlocked(2, true);

        blocker.Process(Down(2, Ctrl));
        blocker.Process(Release(2, Ctrl));

        Assert.Equal(InputDecision.Block, blocker.Process(Down(2, D)));
    }

    [Fact]
    public void KeyHeldBeforeModifier_StaysBlockedUntilReleased_NoStuckKey()
    {
        var blocker = new KeyBlocker();
        blocker.SetBlocked(2, true);

        Assert.Equal(InputDecision.Block, blocker.Process(Down(2, D)));   // caminando con el mando
        blocker.Process(Down(2, Alt));
        Assert.Equal(InputDecision.Block, blocker.Process(Down(2, D)));   // auto-repetición: sigue en el mando
        Assert.Equal(InputDecision.Block, blocker.Process(Release(2, D))); // y se suelta en el mando
    }

    [Fact]
    public void ModifierOnOtherKeyboard_DoesNotUnblock()
    {
        var blocker = new KeyBlocker();
        blocker.SetBlocked(2, true);

        blocker.Process(Down(1, Alt)); // Alt en el teclado del otro jugador

        Assert.Equal(InputDecision.Block, blocker.Process(Down(2, F4)));
    }

    [Fact]
    public void ModifierUsedAsButton_IsBlocked_AndDoesNotUnblock()
    {
        var blocker = new KeyBlocker();
        blocker.SetShortcutModifier(Ctrl, false); // el perfil usa Ctrl como botón
        blocker.SetBlocked(2, true);

        Assert.False(blocker.IsShortcutModifier(2, Ctrl));
        Assert.Equal(InputDecision.Block, blocker.Process(Down(2, Ctrl)));
        Assert.Equal(InputDecision.Block, blocker.Process(Down(2, D)));
    }

    [Fact]
    public void IsShortcutModifierHeld_TracksPressAndRelease()
    {
        var blocker = new KeyBlocker();

        Assert.False(blocker.IsShortcutModifierHeld(1));
        blocker.Process(Down(1, Alt));
        Assert.True(blocker.IsShortcutModifierHeld(1));
        Assert.False(blocker.IsShortcutModifierHeld(2));
        blocker.Process(Release(1, Alt));
        Assert.False(blocker.IsShortcutModifierHeld(1));
    }

    [Fact]
    public void DefaultModifiers_AreCtrlAltWin()
    {
        var blocker = new KeyBlocker();

        Assert.True(blocker.IsShortcutModifier(2, 0x001D));  // LeftCtrl
        Assert.True(blocker.IsShortcutModifier(2, 0xE01D));  // RightCtrl
        Assert.True(blocker.IsShortcutModifier(2, 0x0038));  // LeftAlt
        Assert.True(blocker.IsShortcutModifier(2, 0xE038));  // RightAlt
        Assert.True(blocker.IsShortcutModifier(2, 0xE05B));  // LeftWin
        Assert.True(blocker.IsShortcutModifier(2, 0xE05C));  // RightWin
        Assert.False(blocker.IsShortcutModifier(2, 0x002A)); // LeftShift NO (se usa en juegos)
    }

    [Fact]
    public void ShortcutModifiers_ArePerKeyboard()
    {
        var blocker = new KeyBlocker();
        blocker.SetShortcutModifiers(2, []); // el teclado 2 no tiene atajos
        blocker.SetBlocked(1, true);
        blocker.SetBlocked(2, true);

        Assert.Equal(InputDecision.Block, blocker.Process(Down(2, Alt)));  // en el 2, Alt es una tecla más
        Assert.Equal(InputDecision.Pass, blocker.Process(Down(1, Alt)));   // en el 1, sigue siendo atajo

        blocker.ResetShortcutModifiers(2);
        Assert.True(blocker.IsShortcutModifier(2, 0x0038));
    }

    [Fact]
    public void Process_ReportsRepeats()
    {
        var blocker = new KeyBlocker();

        blocker.Process(Down(1, W), out var first);
        blocker.Process(Down(1, W), out var second);
        blocker.Process(Release(1, W), out var release);

        Assert.False(first);
        Assert.True(second);
        Assert.False(release);
    }
}
