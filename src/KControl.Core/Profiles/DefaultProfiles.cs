using KControl.Core.Output;

namespace KControl.Core.Profiles;

/// <summary>Perfiles de ejemplo.</summary>
public static class DefaultProfiles
{
    /// <summary>
    /// Distribución clásica de fighting games en mando de Xbox 360:
    ///   W A S D → cruceta ·  U I O → X Y RB (puños) ·  J K L → A B RT (patadas)
    /// </summary>
    public static Profile FightingWasd(string name = "Fighting (WASD)") => new()
    {
        Name = name,
        AllowWindowsShortcuts = true,
        Socd = new SocdSettings { Horizontal = SocdMode.Neutral, Vertical = SocdMode.Neutral },
        Bindings =
        [
            new("W", ControllerButton.DPadUp),
            new("A", ControllerButton.DPadLeft),
            new("S", ControllerButton.DPadDown),
            new("D", ControllerButton.DPadRight),
            new("U", ControllerButton.X),
            new("I", ControllerButton.Y),
            new("O", ControllerButton.RightShoulder),
            new("J", ControllerButton.A),
            new("K", ControllerButton.B),
            new("L", ControllerButton.RightTrigger),
            new("Enter", ControllerButton.Start),
            new("Backspace", ControllerButton.Back),
        ],
    };
}
