using KControl.Core.Mapping;
using KControl.Core.Profiles;

namespace KControl.Core.Tests.Mapping;

public class SocdResolverTests
{
    [Theory]
    [InlineData(SocdMode.Neutral)]
    [InlineData(SocdMode.LastWins)]
    [InlineData(SocdMode.NegativePriority)]
    [InlineData(SocdMode.PositivePriority)]
    public void SingleDirection_PassesThrough(SocdMode mode)
    {
        Assert.Equal((true, false), SocdResolver.Resolve(true, false, AxisDirection.Negative, mode));
        Assert.Equal((false, true), SocdResolver.Resolve(false, true, AxisDirection.Positive, mode));
        Assert.Equal((false, false), SocdResolver.Resolve(false, false, AxisDirection.None, mode));
    }

    [Fact]
    public void Neutral_BothHeld_GivesNothing()
    {
        Assert.Equal((false, false), SocdResolver.Resolve(true, true, AxisDirection.Positive, SocdMode.Neutral));
    }

    [Theory]
    [InlineData(AxisDirection.Negative)]
    [InlineData(AxisDirection.Positive)]
    public void Priority_BothHeld_AlwaysGivesThePreferredSide(AxisDirection lastPressed)
    {
        // Da igual cuál se pulsó último: gana siempre la dirección elegida.
        Assert.Equal((true, false), SocdResolver.Resolve(true, true, lastPressed, SocdMode.NegativePriority));
        Assert.Equal((false, true), SocdResolver.Resolve(true, true, lastPressed, SocdMode.PositivePriority));
    }

    [Fact]
    public void LastWins_BothHeld_GivesLastPressed()
    {
        Assert.Equal((false, true), SocdResolver.Resolve(true, true, AxisDirection.Positive, SocdMode.LastWins));
        Assert.Equal((true, false), SocdResolver.Resolve(true, true, AxisDirection.Negative, SocdMode.LastWins));
    }

    [Fact]
    public void AxisState_LastWins_ReleasingLast_ReturnsToFirst()
    {
        var axis = new AxisState();

        axis.Update(AxisDirection.Negative, pressed: true);  // izquierda
        axis.Update(AxisDirection.Positive, pressed: true);  // + derecha → gana derecha
        Assert.Equal((false, true), axis.Resolve(SocdMode.LastWins));

        axis.Update(AxisDirection.Positive, pressed: false); // suelto derecha → vuelve izquierda
        Assert.Equal((true, false), axis.Resolve(SocdMode.LastWins));
    }

    [Fact]
    public void AxisState_TwoKeysSameDirection_NeedsBothReleased()
    {
        var axis = new AxisState();

        axis.Update(AxisDirection.Positive, true);
        axis.Update(AxisDirection.Positive, true);   // segunda tecla de "arriba"
        axis.Update(AxisDirection.Positive, false);
        Assert.Equal((false, true), axis.Resolve(SocdMode.Neutral));

        axis.Update(AxisDirection.Positive, false);
        Assert.Equal((false, false), axis.Resolve(SocdMode.Neutral));
    }

    [Fact]
    public void AxisState_ExtraRelease_NeverGoesNegative()
    {
        var axis = new AxisState();

        axis.Update(AxisDirection.Negative, false);
        axis.Update(AxisDirection.Negative, true);

        Assert.Equal((true, false), axis.Resolve(SocdMode.Neutral));
    }
}
