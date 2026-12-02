using KControl.Core.Input;
using KControl.Core.Players;

namespace KControl.Core.Tests.Players;

public class PlayerRestorerTests
{
    private const string Usb = @"HID\VID_258A&PID_0049&REV_0103&MI_00";
    private const string Laptop = @"ACPI\VEN_MSFT&DEV_0001";

    private static KeyboardDevice Kb(int id, string hw) => new(id, hw);

    private static IReadOnlyList<PlayerRestore> Resolve(IReadOnlyList<SavedPlayer> saved, IReadOnlyList<KeyboardDevice> devices) =>
        PlayerRestorer.Resolve(saved, devices, maxPlayers: 4, profileExists: f => f != "borrado.json");

    [Fact]
    public void SameKeyboards_DifferentNumbers_AreRestored()
    {
        // Tras reiniciar, Interception numeró los teclados distinto: se busca por HardwareId.
        var saved = new[] { new SavedPlayer(0, Usb, "p1.json"), new SavedPlayer(1, Laptop, "p2.json") };
        var devices = new[] { Kb(2, Laptop), Kb(7, Usb) };

        var restored = Resolve(saved, devices);

        Assert.Equal([new PlayerRestore(0, 7, "p1.json"), new PlayerRestore(1, 2, "p2.json")], restored);
    }

    [Fact]
    public void HardwareId_IsCaseInsensitive()
    {
        var restored = Resolve([new SavedPlayer(0, Usb.ToLowerInvariant(), "p1.json")], [Kb(3, Usb)]);

        Assert.Equal(3, Assert.Single(restored).DeviceId);
    }

    [Fact]
    public void KeyboardNotConnected_IsNotRestored()
    {
        Assert.Empty(Resolve([new SavedPlayer(0, Usb, "p1.json")], [Kb(1, Laptop)]));
    }

    [Fact]
    public void TwoIdenticalKeyboardsConnected_IsAmbiguous()
    {
        Assert.Empty(Resolve([new SavedPlayer(0, Usb, "p1.json")], [Kb(5, Usb), Kb(6, Usb)]));
    }

    [Fact]
    public void TwoPlayersWithSameHardwareId_AreAmbiguous_OthersStillRestored()
    {
        var saved = new[] { new SavedPlayer(0, Usb, "p1.json"), new SavedPlayer(1, Usb, "p2.json"), new SavedPlayer(2, Laptop, "p3.json") };

        var restored = Resolve(saved, [Kb(5, Usb), Kb(1, Laptop)]);

        Assert.Equal(new PlayerRestore(2, 1, "p3.json"), Assert.Single(restored));
    }

    [Fact]
    public void MissingProfile_IsNotRestored()
    {
        Assert.Empty(Resolve([new SavedPlayer(0, Usb, "borrado.json")], [Kb(5, Usb)]));
    }

    [Fact]
    public void SlotOutOfRange_IsIgnored()
    {
        Assert.Empty(Resolve([new SavedPlayer(4, Usb, "p1.json"), new SavedPlayer(-1, Laptop, "p1.json")], [Kb(5, Usb), Kb(1, Laptop)]));
    }

    [Fact]
    public void Merge_KeepsUnrestored_WhenSlotAndKeyboardAreFree()
    {
        var current = new[] { new SavedPlayer(1, Laptop, "p2.json") };
        var unrestored = new[] { new SavedPlayer(0, Usb, "p1.json") };

        var merged = PlayerRestorer.Merge(current, unrestored);

        Assert.Equal([new SavedPlayer(0, Usb, "p1.json"), new SavedPlayer(1, Laptop, "p2.json")], merged);
    }

    [Fact]
    public void Merge_DropsUnrestored_WhenSlotOrKeyboardIsTaken()
    {
        var current = new[] { new SavedPlayer(0, Laptop, "p2.json"), new SavedPlayer(2, Usb, "p3.json") };
        var unrestored = new[] { new SavedPlayer(0, "OTRO", "p1.json"), new SavedPlayer(1, Usb, "p1.json") };

        Assert.Equal(current, PlayerRestorer.Merge(current, unrestored));
    }
}
