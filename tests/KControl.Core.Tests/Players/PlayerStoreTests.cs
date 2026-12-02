using KControl.Core.Players;

namespace KControl.Core.Tests.Players;

public class PlayerStoreTests
{
    [Fact]
    public void RoundTrip_KeepsEverything_SortedBySlot()
    {
        var players = new[] { new SavedPlayer(2, @"HID\VID_1532&PID_0098&MI_01", "guilty-gear.json"), new SavedPlayer(0, @"ACPI\VEN_MSFT", "fighting-wasd.json") };

        var json = PlayerStore.Serialize(players);
        var copy = PlayerStore.Deserialize(json);

        Assert.Contains("\"hardwareId\": \"HID\\\\VID_1532&PID_0098&MI_01\"", json); // camelCase, & sin escapar
        Assert.Equal([players[1], players[0]], copy);
    }

    [Fact]
    public void IncompleteAndDuplicateEntries_AreDropped()
    {
        const string json = """
            {
              "players": [
                { "slot": 0, "hardwareId": "A", "profileFile": "p.json" },
                { "slot": 0, "hardwareId": "B", "profileFile": "p.json" },
                { "slot": 1, "profileFile": "p.json" },
                { "slot": 2, "hardwareId": "C", "profileFile": "" },
              ],
            }
            """;

        Assert.Equal([new SavedPlayer(0, "A", "p.json")], PlayerStore.Deserialize(json));
    }

    [Fact]
    public void BrokenJson_ThrowsFormatException()
    {
        Assert.Throws<FormatException>(() => PlayerStore.Deserialize("{ \"players\": "));
    }

    [Fact]
    public void SaveAndLoad_File()
    {
        var dir = Path.Combine(Path.GetTempPath(), "kcontrol-tests-" + Guid.NewGuid().ToString("N"));
        var path = Path.Combine(dir, "players.json");
        try
        {
            Assert.Empty(PlayerStore.Load(path)); // no existe todavía

            PlayerStore.Save(path, [new SavedPlayer(1, "X", "p.json")]);

            Assert.Equal([new SavedPlayer(1, "X", "p.json")], PlayerStore.Load(path));
            Assert.False(File.Exists(path + ".tmp"));
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
        }
    }
}
