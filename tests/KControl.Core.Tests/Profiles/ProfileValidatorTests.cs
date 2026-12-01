using KControl.Core.Output;
using KControl.Core.Profiles;

namespace KControl.Core.Tests.Profiles;

public class ProfileValidatorTests
{
    private static Profile Make(params KeyBinding[] bindings) => new() { Name = "Test", Bindings = [.. bindings] };

    [Fact]
    public void DefaultProfile_IsValid()
    {
        Assert.Empty(ProfileValidator.Validate(DefaultProfiles.FightingWasd()));
    }

    [Fact]
    public void SameKeyTwice_IsAnError()
    {
        var errors = ProfileValidator.Validate(Make(
            new("W", ControllerButton.DPadUp),
            new("W", ControllerButton.A)));

        var error = Assert.Single(errors);
        Assert.Contains("\"W\"", error);
        Assert.Contains("2 veces", error);
    }

    [Fact]
    public void SameKeyWrittenDifferently_IsDetected()
    {
        // "w", "W" y "0x11" son la misma tecla física.
        var errors = ProfileValidator.Validate(Make(
            new("W", ControllerButton.DPadUp),
            new("w", ControllerButton.A),
            new("0x0011", ControllerButton.B)));

        Assert.Contains("3 veces", Assert.Single(errors));
    }

    [Fact]
    public void TwoKeysForTheSameButton_IsAllowed()
    {
        Assert.Empty(ProfileValidator.Validate(Make(
            new("W", ControllerButton.DPadUp),
            new("Space", ControllerButton.DPadUp))));
    }

    [Fact]
    public void UnknownKey_IsAnError()
    {
        var error = Assert.Single(ProfileValidator.Validate(Make(new KeyBinding("Arriba", ControllerButton.DPadUp))));
        Assert.Contains("desconocida", error);
        Assert.Contains("#1", error);
    }

    [Fact]
    public void FakeShift_CannotBeBound()
    {
        var error = Assert.Single(ProfileValidator.Validate(Make(new KeyBinding("0xE02A", ControllerButton.A))));
        Assert.Contains("no es una tecla física", error);
    }

    [Fact]
    public void InvalidButton_IsAnError()
    {
        var error = Assert.Single(ProfileValidator.Validate(Make(new KeyBinding("W", (ControllerButton)99))));
        Assert.Contains("botón no válido", error);
    }

    [Fact]
    public void EmptyNameAndNoBindings_AreErrors()
    {
        var errors = ProfileValidator.Validate(new Profile { Name = " ", Bindings = [] });

        Assert.Equal(2, errors.Count);
    }

    [Fact]
    public void NullProfile_IsAnError()
    {
        Assert.Single(ProfileValidator.Validate(null));
    }
}
