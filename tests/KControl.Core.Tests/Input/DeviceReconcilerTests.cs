using KControl.Core.Input;

namespace KControl.Core.Tests.Input;

public class DeviceReconcilerTests
{
    private const string Usb = @"HID\VID_258A&PID_0049&REV_0103&MI_00";
    private const string Laptop = @"ACPI\VEN_MSFT&DEV_0001";
    private const string Razer = @"HID\VID_1532&PID_0098&REV_0200&MI_01&Col01";

    private static KeyboardDevice Kb(int id, string hw) => new(id, hw);

    [Fact]
    public void NothingChanged_NoChanges()
    {
        var devices = new[] { Kb(1, Laptop), Kb(5, Usb) };
        var players = new[] { new PlayerDeviceBinding(0, 5, Usb), new PlayerDeviceBinding(1, 1, Laptop) };

        Assert.Empty(DeviceReconciler.Reconcile(players, devices, devices));
    }

    [Fact]
    public void KeyboardUnplugged_PlayerDisconnected()
    {
        var before = new[] { Kb(1, Laptop), Kb(5, Usb) };
        var after = new[] { Kb(1, Laptop) };
        var players = new[] { new PlayerDeviceBinding(0, 5, Usb) };

        var change = Assert.Single(DeviceReconciler.Reconcile(players, before, after));

        Assert.Equal(new PlayerDeviceChange(0, PlayerDeviceChangeKind.Disconnected, 5), change);
    }

    [Fact]
    public void OtherKeyboardTookTheSameNumber_PlayerDisconnected()
    {
        // Se desenchufó el USB (5) y en su hueco apareció el Razer: NO es el teclado del jugador.
        var before = new[] { Kb(5, Usb) };
        var after = new[] { Kb(5, Razer) };
        var players = new[] { new PlayerDeviceBinding(0, 5, Usb) };

        var change = Assert.Single(DeviceReconciler.Reconcile(players, before, after));

        Assert.Equal(PlayerDeviceChangeKind.Disconnected, change.Kind);
    }

    [Fact]
    public void WaitingPlayer_KeyboardReappears_Reconnected()
    {
        var before = new[] { Kb(1, Laptop) };
        var after = new[] { Kb(1, Laptop), Kb(3, Usb) }; // volvió con otro número
        var players = new[] { new PlayerDeviceBinding(0, null, Usb) };

        var change = Assert.Single(DeviceReconciler.Reconcile(players, before, after));

        Assert.Equal(new PlayerDeviceChange(0, PlayerDeviceChangeKind.Reconnected, 3), change);
    }

    [Fact]
    public void UnplugAndReplugBetweenTwoChecks_DisconnectedAndReconnectedAtOnce()
    {
        var before = new[] { Kb(5, Usb) };
        var after = new[] { Kb(2, Usb) };
        var players = new[] { new PlayerDeviceBinding(0, 5, Usb) };

        var changes = DeviceReconciler.Reconcile(players, before, after);

        Assert.Equal(
            [
                new PlayerDeviceChange(0, PlayerDeviceChangeKind.Disconnected, 5),
                new PlayerDeviceChange(0, PlayerDeviceChangeKind.Reconnected, 2),
            ],
            changes);
    }

    [Fact]
    public void IdenticalKeyboardAlreadyConnected_IsNeverStolen()
    {
        // Dos teclados iguales: el del jugador se desenchufa; el otro (que alguien usa para escribir) sigue ahí.
        var before = new[] { Kb(4, Usb), Kb(5, Usb) };
        var after = new[] { Kb(4, Usb) };
        var players = new[] { new PlayerDeviceBinding(0, 5, Usb) };

        var change = Assert.Single(DeviceReconciler.Reconcile(players, before, after));

        Assert.Equal(PlayerDeviceChangeKind.Disconnected, change.Kind); // y NO se reconecta al 4
    }

    [Fact]
    public void TwoIdenticalKeyboardsWaiting_IsAmbiguous_NoAutoReconnect()
    {
        var before = Array.Empty<KeyboardDevice>();
        var after = new[] { Kb(2, Usb), Kb(3, Usb) };
        var players = new[] { new PlayerDeviceBinding(0, null, Usb), new PlayerDeviceBinding(1, null, Usb) };

        Assert.Empty(DeviceReconciler.Reconcile(players, before, after));
    }

    [Fact]
    public void KeyboardOfConnectedPlayer_IsNotACandidate()
    {
        // Jugador 1 tiene el teclado 3; el jugador 2 espera un teclado igual. El 3 no es candidato.
        var before = new[] { Kb(3, Usb) };
        var after = new[] { Kb(3, Usb) };
        var players = new[] { new PlayerDeviceBinding(0, 3, Usb), new PlayerDeviceBinding(1, null, Usb) };

        Assert.Empty(DeviceReconciler.Reconcile(players, before, after));
    }

    [Fact]
    public void PlayerWithoutKeyboard_IsIgnored()
    {
        var after = new[] { Kb(3, Usb) };
        var players = new[] { new PlayerDeviceBinding(0, null, null) };

        Assert.Empty(DeviceReconciler.Reconcile(players, [], after));
    }

    [Fact]
    public void HardwareIdComparison_IgnoresCase()
    {
        var before = new[] { Kb(5, Usb) };
        var after = new[] { Kb(5, Usb.ToLowerInvariant()) };
        var players = new[] { new PlayerDeviceBinding(0, 5, Usb) };

        Assert.Empty(DeviceReconciler.Reconcile(players, before, after));
    }

    [Fact]
    public void SameDevices_DetectsChanges()
    {
        var a = new[] { Kb(1, Laptop), Kb(5, Usb) };

        Assert.True(DeviceReconciler.SameDevices(a, [Kb(1, Laptop), Kb(5, Usb)]));
        Assert.False(DeviceReconciler.SameDevices(a, [Kb(1, Laptop)]));
        Assert.False(DeviceReconciler.SameDevices(a, [Kb(1, Laptop), Kb(5, Razer)]));
    }

    [Fact]
    public void RemovedDevices_FindsUnpluggedAndReplacedNumbers()
    {
        var removed = DeviceReconciler.RemovedDevices(
            [Kb(1, Laptop), Kb(5, Usb), Kb(6, Razer)],
            [Kb(1, Laptop), Kb(6, Usb)]);
        Assert.Equal([5, 6], removed);
    }
}
