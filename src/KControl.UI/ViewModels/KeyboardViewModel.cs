using System.Text.RegularExpressions;
using CommunityToolkit.Mvvm.ComponentModel;
using KControl.Core.Input;

namespace KControl.UI.ViewModels;

/// <summary>Una fila de la pestaña "Teclados".</summary>
public sealed partial class KeyboardViewModel : ObservableObject
{
    public KeyboardViewModel(KeyboardDevice device)
    {
        DeviceId = device.DeviceId;
        HardwareId = device.HardwareId;
        Model = Describe(device.HardwareId);
    }

    public int DeviceId { get; }

    public string Label => $"Teclado {DeviceId}";

    public string HardwareId { get; }

    /// <summary>Descripción corta: "USB · VID 258A · PID 0049 · interfaz 00" o "Integrado (ACPI)".</summary>
    public string Model { get; }

    [ObservableProperty]
    public partial string? PlayerLabel { get; set; }

    /// <summary>Se encendió hace un momento (indicador de actividad).</summary>
    [ObservableProperty]
    public partial bool IsActive { get; set; }

    public DateTime LastActivity { get; set; }

    private static string Describe(string hardwareId)
    {
        if (hardwareId.StartsWith("ACPI", StringComparison.OrdinalIgnoreCase)) return "Integrado (ACPI) · normalmente el del portátil";

        var match = IdPattern().Match(hardwareId);
        if (!match.Success) return hardwareId;

        var text = $"USB/HID · VID {match.Groups["vid"].Value} · PID {match.Groups["pid"].Value}";
        if (match.Groups["mi"].Success) text += $" · interfaz {match.Groups["mi"].Value}";
        return text;
    }

    [GeneratedRegex(@"VID_(?<vid>[0-9A-F]{4}).*?PID_(?<pid>[0-9A-F]{4})(?:.*?MI_(?<mi>[0-9A-F]{2}))?", RegexOptions.IgnoreCase)]
    private static partial Regex IdPattern();
}
