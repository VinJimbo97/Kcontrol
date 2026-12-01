using System.Windows.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace KControl.UI.ViewModels;

/// <summary>Una tarjeta de jugador: su teclado, su perfil y su mando.</summary>
public sealed partial class PlayerViewModel : ObservableObject
{
    private static readonly Brush[] Accents =
    [
        Frozen(0x00, 0x99, 0xBC), // cian
        Frozen(0xC2, 0x39, 0xB3), // magenta
        Frozen(0x49, 0x82, 0x05), // verde
        Frozen(0xCA, 0x50, 0x10), // naranja
    ];

    private readonly MainViewModel _main;

    public PlayerViewModel(MainViewModel main, int slot)
    {
        _main = main;
        Slot = slot;
    }

    /// <summary>0–3 (índice interno).</summary>
    public int Slot { get; }

    public string Title => $"Jugador {Slot + 1}";

    public Brush AccentBrush => Accents[Slot];

    public ButtonStatesViewModel Buttons { get; } = new();

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasKeyboard))]
    [NotifyCanExecuteChangedFor(nameof(UnassignCommand))]
    public partial int? DeviceId { get; set; }

    public bool HasKeyboard => DeviceId is not null;

    /// <summary>Su teclado se desenchufó; el mando sigue conectado esperando que vuelva.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(UnassignCommand))]
    public partial bool IsWaitingForReconnect { get; set; }

    private bool CanUnassign() => HasKeyboard || IsWaitingForReconnect;

    [ObservableProperty]
    public partial string KeyboardLabel { get; set; } = "Sin teclado";

    [ObservableProperty]
    public partial string? KeyboardDetail { get; set; }

    [ObservableProperty]
    public partial ProfileItemViewModel? SelectedProfile { get; set; }

    /// <summary>Evita reaplicar el perfil cuando el cambio viene del propio MainViewModel.</summary>
    internal bool SuppressProfileApply { get; set; }

    partial void OnSelectedProfileChanged(ProfileItemViewModel? value)
    {
        if (!SuppressProfileApply) _main.ApplyPlayerProfile(this);
    }

    [RelayCommand]
    private void AssignKeyboard() => _main.BeginIdentify(this);

    [RelayCommand(CanExecute = nameof(CanUnassign))]
    private void Unassign() => _main.UnassignPlayer(this);

    private static Brush Frozen(byte r, byte g, byte b)
    {
        var brush = new SolidColorBrush(Color.FromRgb(r, g, b));
        brush.Freeze(); // inmutable: más rápido y se puede compartir entre hilos
        return brush;
    }
}
