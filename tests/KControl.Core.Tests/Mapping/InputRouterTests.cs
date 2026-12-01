using KControl.Core.Input;
using KControl.Core.Mapping;
using KControl.Core.Output;
using KControl.Core.Profiles;

namespace KControl.Core.Tests.Mapping;

public class InputRouterTests
{
    // Scan codes
    private const ushort W = 0x11, A = 0x1E, S = 0x1F, D = 0x20, J = 0x24, Space = 0x39, Alt = 0x38, Ctrl = 0x1D, Esc = 0x01, Tab = 0x0F;

    /// <summary>Mando falso: guarda lo último que se envió y cuántos informes llegaron.</summary>
    private sealed class FakeController : IVirtualController
    {
        private ControllerButtonSet _pending;

        public ControllerButtonSet Sent { get; private set; }
        public int Reports { get; private set; }
        public int PlayerIndex => 0;

        public void Connect() { }
        public bool SetButton(ControllerButton button, bool pressed)
        {
            var before = _pending;
            _pending = _pending.With(button, pressed);
            return before != _pending;
        }
        public bool ReleaseAll() { var changed = !_pending.IsEmpty; _pending = default; return changed; }
        public void SubmitReport() { Sent = _pending; Reports++; }
        public void Dispose() { }
    }

    private static KeyEvent Down(int device, ushort scan) => new(device, scan, KeyFlags.None, 0);
    private static KeyEvent Up(int device, ushort scan) => new(device, scan, KeyFlags.Up, 0);

    private static InputDecision Press(InputRouter router, KeyEvent e) => router.Process(e, out _);

    private static (InputRouter Router, FakeController Pad1, FakeController Pad2) TwoPlayers(Profile? profile = null)
    {
        var router = new InputRouter();
        var pad1 = new FakeController();
        var pad2 = new FakeController();
        router.Assign(1, profile ?? DefaultProfiles.FightingWasd(), pad1);
        router.Assign(5, profile ?? DefaultProfiles.FightingWasd(), pad2);
        return (router, pad1, pad2);
    }

    [Fact]
    public void SameKey_OnTwoKeyboards_GoesToTwoControllers()
    {
        // La idea central del proyecto: (Teclado 1, A) → Mando 1, (Teclado 5, A) → Mando 2.
        var (router, pad1, pad2) = TwoPlayers();

        Assert.Equal(InputDecision.Block, Press(router, Down(1, A)));
        Assert.True(pad1.Sent.Contains(ControllerButton.DPadLeft));
        Assert.True(pad2.Sent.IsEmpty);

        Press(router, Down(5, A));
        Assert.True(pad2.Sent.Contains(ControllerButton.DPadLeft));

        Press(router, Up(1, A));
        Assert.True(pad1.Sent.IsEmpty);
        Assert.True(pad2.Sent.Contains(ControllerButton.DPadLeft)); // el jugador 2 sigue caminando
    }

    [Fact]
    public void ProcessReportsResultingButtons()
    {
        var (router, _, _) = TwoPlayers();

        router.Process(Down(1, D), out var result);

        Assert.Equal(RouteResultKind.ControllerUpdated, result.Kind);
        Assert.Equal(1, result.DeviceId);
        Assert.Equal(new ControllerButtonSet().With(ControllerButton.DPadRight, true), result.Buttons);
    }

    [Fact]
    public void Socd_Neutral_LeftPlusRight_IsNeutral()
    {
        var (router, pad1, _) = TwoPlayers();

        Press(router, Down(1, A));
        Press(router, Down(1, D));
        Assert.False(pad1.Sent.Contains(ControllerButton.DPadLeft));
        Assert.False(pad1.Sent.Contains(ControllerButton.DPadRight));

        Press(router, Up(1, A));
        Assert.True(pad1.Sent.Contains(ControllerButton.DPadRight));
    }

    [Fact]
    public void Socd_LastWins_LeftPlusRight_IsRight()
    {
        var profile = DefaultProfiles.FightingWasd();
        profile.Socd.Horizontal = SocdMode.LastWins;
        var (router, pad1, _) = TwoPlayers(profile);

        Press(router, Down(1, A));
        Press(router, Down(1, D));
        Assert.True(pad1.Sent.Contains(ControllerButton.DPadRight));
        Assert.False(pad1.Sent.Contains(ControllerButton.DPadLeft));

        Press(router, Up(1, D));
        Assert.True(pad1.Sent.Contains(ControllerButton.DPadLeft));
    }

    [Fact]
    public void Socd_IsIndependentPerKeyboard()
    {
        // Jugador 1 con A+D (neutral) no afecta al jugador 2 con D.
        var (router, pad1, pad2) = TwoPlayers();

        Press(router, Down(1, A));
        Press(router, Down(5, D));
        Press(router, Down(1, D));

        Assert.False(pad1.Sent.Contains(ControllerButton.DPadRight));
        Assert.True(pad2.Sent.Contains(ControllerButton.DPadRight));
    }

    [Fact]
    public void Repeats_DoNotSendReports_NorCountTwice()
    {
        var (router, pad1, _) = TwoPlayers();

        Press(router, Down(1, J));
        var reports = pad1.Reports;
        Press(router, Down(1, J)); // auto-repetición
        Press(router, Down(1, J));
        Assert.Equal(reports, pad1.Reports);

        Press(router, Up(1, J)); // una sola liberación basta
        Assert.False(pad1.Sent.Contains(ControllerButton.A));
    }

    [Fact]
    public void TwoKeysSameButton_ReleasedOnlyWhenBothUp()
    {
        var profile = DefaultProfiles.FightingWasd();
        profile.Bindings.Add(new KeyBinding("Space", ControllerButton.DPadUp));
        var (router, pad1, _) = TwoPlayers(profile);

        Press(router, Down(1, W));
        Press(router, Down(1, Space));
        Press(router, Up(1, W));
        Assert.True(pad1.Sent.Contains(ControllerButton.DPadUp));

        Press(router, Up(1, Space));
        Assert.False(pad1.Sent.Contains(ControllerButton.DPadUp));
    }

    [Fact]
    public void UnmappedKey_IsBlocked_ButMovesNothing()
    {
        var (router, pad1, _) = TwoPlayers();

        router.Process(Down(1, 0x2C /* Z */), out var result);

        Assert.Equal(RouteResultKind.None, result.Kind);
        Assert.Equal(0, pad1.Reports);
    }

    [Fact]
    public void UnassignedKeyboard_PassesThrough()
    {
        var (router, _, _) = TwoPlayers();

        Assert.Equal(InputDecision.Pass, Press(router, Down(3, A)));
    }

    [Fact]
    public void AltTab_OnPlayerKeyboard_ReachesWindows()
    {
        var (router, pad1, _) = TwoPlayers();

        Assert.Equal(InputDecision.Pass, Press(router, Down(1, Alt)));
        Assert.Equal(InputDecision.Pass, Press(router, Down(1, Tab)));
        Assert.Equal(0, pad1.Reports);
    }

    [Fact]
    public void ModifierUsedAsButton_IsAButton_NotAShortcut()
    {
        var profile = DefaultProfiles.FightingWasd();
        profile.Bindings.Add(new KeyBinding("LeftCtrl", ControllerButton.LeftShoulder));
        var (router, pad1, _) = TwoPlayers(profile);

        Assert.Equal(InputDecision.Block, Press(router, Down(1, Ctrl)));
        Assert.True(pad1.Sent.Contains(ControllerButton.LeftShoulder));
        Assert.Equal(InputDecision.Block, Press(router, Down(1, A))); // Ctrl NO convierte el teclado en teclado
        Assert.True(pad1.Sent.Contains(ControllerButton.DPadLeft));
    }

    [Fact]
    public void WindowsShortcutsDisabled_AltIsBlocked()
    {
        var profile = DefaultProfiles.FightingWasd();
        profile.AllowWindowsShortcuts = false;
        var (router, _, _) = TwoPlayers(profile);

        Assert.Equal(InputDecision.Block, Press(router, Down(1, Alt)));
        Assert.Equal(InputDecision.Block, Press(router, Down(1, Tab)));
    }

    [Fact]
    public void Panic_ReleasesEveryController_AndStopsBlocking()
    {
        var (router, pad1, pad2) = TwoPlayers();
        Press(router, Down(1, D));
        Press(router, Down(5, A));

        Press(router, Down(5, Ctrl));
        Press(router, Down(5, Alt));
        router.Process(Down(5, Esc), out var result);

        Assert.Equal(RouteResultKind.Panic, result.Kind);
        Assert.True(pad1.Sent.IsEmpty);
        Assert.True(pad2.Sent.IsEmpty);
        Assert.False(router.Enabled);
        Assert.Equal(InputDecision.Pass, Press(router, Down(1, W)));
    }

    [Fact]
    public void Disabled_ReleasesButtons_AndReenabledWorksAgain()
    {
        var (router, pad1, _) = TwoPlayers();
        Press(router, Down(1, J));

        router.Enabled = false;
        Assert.True(pad1.Sent.IsEmpty);
        Press(router, Up(1, J));

        router.Enabled = true;
        Press(router, Down(1, J));
        Assert.True(pad1.Sent.Contains(ControllerButton.A));
    }

    [Fact]
    public void Identify_ReservesFirstNewKeyboard_AndBlocksThatKey()
    {
        var router = new InputRouter { IdentifyNewKeyboards = true };

        var decision = router.Process(Down(4, J), out var result);

        Assert.Equal(RouteResultKind.KeyboardIdentified, result.Kind);
        Assert.Equal(4, result.DeviceId);
        Assert.Equal(InputDecision.Block, decision);
        Assert.Equal(InputDecision.Block, Press(router, Up(4, J))); // su liberación también
    }

    [Fact]
    public void Identify_IgnoresShortcuts()
    {
        var router = new InputRouter { IdentifyNewKeyboards = true };

        router.Process(Down(4, Alt), out var r1);
        router.Process(Down(4, Tab), out var r2);

        Assert.Equal(RouteResultKind.None, r1.Kind);
        Assert.Equal(RouteResultKind.None, r2.Kind);
    }

    [Fact]
    public void Unassign_ReleasesButtons_AndKeyboardIsKeyboardAgain()
    {
        var (router, pad1, _) = TwoPlayers();
        Press(router, Down(1, D));

        router.Unassign(1);

        Assert.True(pad1.Sent.IsEmpty);
        Assert.Equal(InputDecision.Pass, Press(router, Down(1, W)));
    }

    [Fact]
    public void Assign_InvalidProfile_Throws()
    {
        var router = new InputRouter();
        var bad = new Profile { Name = "Malo", Bindings = [new("W", ControllerButton.A), new("W", ControllerButton.B)] };

        Assert.Throws<ProfileValidationException>(() => router.Assign(1, bad, new FakeController()));
    }

    [Fact]
    public void Assign_SameControllerToTwoKeyboards_Throws()
    {
        var router = new InputRouter();
        var pad = new FakeController();
        router.Assign(1, DefaultProfiles.FightingWasd(), pad);

        Assert.Throws<InvalidOperationException>(() => router.Assign(2, DefaultProfiles.FightingWasd(), pad));
    }

    [Fact]
    public void SameProfile_CanBeUsedByTwoKeyboards()
    {
        // Validación solo intra-perfil: compartir perfil (mismas teclas) entre teclados es lo normal.
        var shared = DefaultProfiles.FightingWasd();
        var (router, pad1, pad2) = TwoPlayers(shared);

        Press(router, Down(1, W));
        Press(router, Down(5, S));

        Assert.True(pad1.Sent.Contains(ControllerButton.DPadUp));
        Assert.True(pad2.Sent.Contains(ControllerButton.DPadDown));
    }
}
