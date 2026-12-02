using KControl.Core.Output;
using KControl.Core.Profiles;

namespace KControl.Core.Tests.Profiles;

public class ProfileSerializerTests
{
    [Fact]
    public void RoundTrip_KeepsEverything()
    {
        var original = DefaultProfiles.FightingWasd("Guilty Gear – Jugador 1");
        original.Socd.Vertical = SocdMode.LastWins;
        original.AllowWindowsShortcuts = false;

        var copy = ProfileSerializer.Deserialize(ProfileSerializer.Serialize(original));

        Assert.Equal(original.Name, copy.Name);
        Assert.False(copy.AllowWindowsShortcuts);
        Assert.Equal(SocdMode.Neutral, copy.Socd.Horizontal);
        Assert.Equal(SocdMode.LastWins, copy.Socd.Vertical);
        Assert.Equal(original.Bindings, copy.Bindings); // KeyBinding es record: compara por valor
    }

    [Theory]
    [InlineData(DirectionsOutput.DPad)]
    [InlineData(DirectionsOutput.LeftStick)]
    [InlineData(DirectionsOutput.Both)]
    public void RoundTrip_KeepsDirectionsOutput(DirectionsOutput output)
    {
        var original = DefaultProfiles.FightingWasd();
        original.DirectionsOutput = output;
        original.Bindings.Add(new KeyBinding("Up", ControllerButton.LeftStickUp));

        var json = ProfileSerializer.Serialize(original);
        var copy = ProfileSerializer.Deserialize(json);

        Assert.Contains($"\"directionsOutput\": \"{output}\"", json);
        Assert.Equal(output, copy.DirectionsOutput);
        Assert.Equal(original.Bindings, copy.Bindings);
    }

    [Fact]
    public void MissingDirectionsOutput_DefaultsToDPad()
    {
        const string json = """{ "name": "Viejo", "bindings": [ { "key": "W", "button": "DPadUp" } ] }""";

        Assert.Equal(DirectionsOutput.DPad, ProfileSerializer.Deserialize(json).DirectionsOutput);
    }

    [Fact]
    public void Json_IsHumanReadable()
    {
        var json = ProfileSerializer.Serialize(DefaultProfiles.FightingWasd("Jugador – Ñandú"));

        Assert.Contains("\"name\": \"Jugador – Ñandú\"", json);   // tildes tal cual, camelCase
        Assert.Contains("\"button\": \"DPadUp\"", json);          // enums como texto
        Assert.Contains("\"horizontal\": \"Neutral\"", json);
    }

    [Fact]
    public void HandWrittenJson_WithCommentsAndTrailingCommas_IsAccepted()
    {
        const string json = """
            {
              // mi perfil
              "name": "A mano",
              "socd": { "horizontal": "lastWins", "vertical": "Neutral" },
              "bindings": [
                { "key": "Left", "button": "DPadLeft" },
                { "key": "Right", "button": "DPadRight" },
              ],
            }
            """;

        var profile = ProfileSerializer.Deserialize(json);

        Assert.Equal("A mano", profile.Name);
        Assert.True(profile.AllowWindowsShortcuts); // valor por defecto si no se escribe
        Assert.Equal(SocdMode.LastWins, profile.Socd.Horizontal);
        Assert.Equal(new KeyBinding("Left", ControllerButton.DPadLeft), profile.Bindings[0]);
        Assert.Empty(ProfileValidator.Validate(profile));
    }

    [Fact]
    public void UnknownButtonName_GivesFriendlyError()
    {
        const string json = """{ "name": "X", "bindings": [ { "key": "W", "button": "Saltar" } ] }""";

        var ex = Assert.Throws<ProfileFormatException>(() => ProfileSerializer.Deserialize(json));
        Assert.Contains("línea", ex.Message);
    }

    [Fact]
    public void ButtonAsNumber_IsRejected()
    {
        const string json = """{ "name": "X", "bindings": [ { "key": "W", "button": 3 } ] }""";

        Assert.Throws<ProfileFormatException>(() => ProfileSerializer.Deserialize(json));
    }

    [Fact]
    public void BrokenJson_GivesFriendlyError()
    {
        Assert.Throws<ProfileFormatException>(() => ProfileSerializer.Deserialize("{ \"name\": "));
    }

    [Theory]
    [InlineData("Guilty Gear – Jugador 1", "guilty-gear-jugador-1.json")]
    [InlineData("Ñandú Pérez", "nandu-perez.json")]
    [InlineData("  ¡Hola!  ", "hola.json")]
    [InlineData("", "perfil.json")]
    [InlineData("***", "perfil.json")]
    public void ToFileName_IsSafe(string name, string expected)
    {
        Assert.Equal(expected, ProfileLibrary.ToFileName(name));
    }

    [Fact]
    public void Library_SaveNew_NeverOverwrites_AndSaveExisting_Does()
    {
        var dir = Path.Combine(Path.GetTempPath(), "kcontrol-tests-" + Guid.NewGuid().ToString("N"));
        try
        {
            var first = ProfileLibrary.Save(DefaultProfiles.FightingWasd("Mi perfil"), dir);
            var second = ProfileLibrary.Save(DefaultProfiles.FightingWasd("Mi perfil"), dir);
            Assert.EndsWith("mi-perfil.json", first);
            Assert.EndsWith("mi-perfil-2.json", second);

            var renamed = DefaultProfiles.FightingWasd("Otro nombre");
            Assert.Equal(first, ProfileLibrary.Save(renamed, dir, first)); // editar = mismo archivo
            Assert.Equal("Otro nombre", ProfileSerializer.Load(first).Name);

            ProfileLibrary.Delete(second);
            Assert.False(File.Exists(second));
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public void Library_CreatesDefaultAndLoadsIt()
    {
        var dir = Path.Combine(Path.GetTempPath(), "kcontrol-tests-" + Guid.NewGuid().ToString("N"));
        try
        {
            Assert.True(ProfileLibrary.EnsureDefaults(dir));
            Assert.False(ProfileLibrary.EnsureDefaults(dir)); // la segunda vez no crea nada

            File.WriteAllText(Path.Combine(dir, "z-roto.json"), "{ esto no es json");

            var results = ProfileLibrary.LoadAll(dir);

            Assert.Equal(2, results.Count);
            Assert.True(results[0].IsValid);
            Assert.False(results[1].IsValid);
            Assert.NotEmpty(results[1].Errors);
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public void Save_OverwritesAtomically_AndLeavesNoTempFile()
    {
        var dir = Path.Combine(Path.GetTempPath(), "kcontrol-tests-" + Guid.NewGuid().ToString("N"));
        try
        {
            var path = Path.Combine(dir, "p.json");
            ProfileSerializer.Save(DefaultProfiles.FightingWasd("Uno"), path);
            ProfileSerializer.Save(DefaultProfiles.FightingWasd("Dos"), path);

            Assert.Equal("Dos", ProfileSerializer.Load(path).Name);
            Assert.Equal(["p.json"], Directory.GetFiles(dir).Select(Path.GetFileName));
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
        }
    }
}
