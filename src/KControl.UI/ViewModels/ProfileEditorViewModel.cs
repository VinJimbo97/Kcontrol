using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using KControl.Core.Input;
using KControl.Core.Output;
using KControl.Core.Profiles;

namespace KControl.UI.ViewModels;

public sealed record SocdOption(SocdMode Mode, string Label);

public sealed record DirectionsOutputOption(DirectionsOutput Mode, string Label);

/// <summary>
/// Editor de un perfil. Trabaja sobre una COPIA: el archivo no cambia hasta pulsar "Guardar".
/// </summary>
public sealed partial class ProfileEditorViewModel : ObservableObject
{
    /// <summary>Opciones de SOCD para izquierda + derecha.</summary>
    public static IReadOnlyList<SocdOption> SocdHorizontalOptions { get; } =
    [
        new(SocdMode.Neutral, "Neutral (se anulan)"),
        new(SocdMode.LastWins, "Gana la última pulsada"),
        new(SocdMode.NegativePriority, "Gana izquierda"),
        new(SocdMode.PositivePriority, "Gana derecha"),
    ];

    /// <summary>Opciones de SOCD para arriba + abajo ("gana arriba" es el estándar tipo Hitbox).</summary>
    public static IReadOnlyList<SocdOption> SocdVerticalOptions { get; } =
    [
        new(SocdMode.Neutral, "Neutral (se anulan)"),
        new(SocdMode.LastWins, "Gana la última pulsada"),
        new(SocdMode.PositivePriority, "Gana arriba (estilo Hitbox)"),
        new(SocdMode.NegativePriority, "Gana abajo"),
    ];

    public static IReadOnlyList<DirectionsOutputOption> DirectionsOutputOptions { get; } =
    [
        new(DirectionsOutput.DPad, "Cruceta"),
        new(DirectionsOutput.LeftStick, "Stick izquierdo"),
        new(DirectionsOutput.Both, "Cruceta y stick izquierdo"),
    ];

    // Orden y nombres de los botones en el editor.
    private static readonly (ControllerButton Button, string Label)[] Layout =
    [
        (ControllerButton.DPadUp, "Cruceta ↑"),
        (ControllerButton.DPadDown, "Cruceta ↓"),
        (ControllerButton.DPadLeft, "Cruceta ←"),
        (ControllerButton.DPadRight, "Cruceta →"),
        (ControllerButton.A, "A"),
        (ControllerButton.B, "B"),
        (ControllerButton.X, "X"),
        (ControllerButton.Y, "Y"),
        (ControllerButton.LeftShoulder, "LB"),
        (ControllerButton.RightShoulder, "RB"),
        (ControllerButton.LeftTrigger, "LT"),
        (ControllerButton.RightTrigger, "RT"),
        (ControllerButton.Start, "Start"),
        (ControllerButton.Back, "Back"),
        (ControllerButton.LeftThumb, "L3 (stick izq.)"),
        (ControllerButton.RightThumb, "R3 (stick der.)"),
        (ControllerButton.Guide, "Guide (botón Xbox)"),
        (ControllerButton.LeftStickUp, "Stick izq. ↑"),
        (ControllerButton.LeftStickDown, "Stick izq. ↓"),
        (ControllerButton.LeftStickLeft, "Stick izq. ←"),
        (ControllerButton.LeftStickRight, "Stick izq. →"),
    ];

    private readonly MainViewModel _main;
    private bool _loading = true;

    public ProfileEditorViewModel(MainViewModel main, Profile profile, string? filePath)
    {
        _main = main;
        FilePath = filePath;

        Name = profile.Name;
        AllowWindowsShortcuts = profile.AllowWindowsShortcuts;
        SocdHorizontal = profile.Socd?.Horizontal ?? SocdMode.Neutral;
        SocdVertical = profile.Socd?.Vertical ?? SocdMode.Neutral;
        DirectionsOutput = profile.DirectionsOutput;

        foreach (var (button, label) in Layout) Rows.Add(new BindingRowViewModel(this, button, label));

        var skipped = new List<string>();
        foreach (var binding in profile.Bindings ?? [])
        {
            var row = Rows.FirstOrDefault(r => r.Button == binding?.Button);
            if (row is null || !KeyCodes.TryParse(binding?.Key, out var code) || KeyCodes.IsFakeShift(code))
            {
                skipped.Add(binding?.Key ?? "(vacía)");
                continue;
            }

            var name = KeyCodes.GetName(code);
            if (!row.Keys.Contains(name)) row.Keys.Add(name);
        }

        if (skipped.Count > 0) Notice = $"Se ignoraron teclas no válidas: {string.Join(", ", skipped)}.";

        _loading = false;
        Validate();
        IsDirty = filePath is null; // un perfil nuevo empieza "sin guardar"
    }

    /// <summary>Archivo del perfil, o null si es nuevo y aún no se guardó.</summary>
    public string? FilePath { get; }

    public ObservableCollection<BindingRowViewModel> Rows { get; } = [];

    public ObservableCollection<string> Errors { get; } = [];

    public bool HasErrors => Errors.Count > 0;

    [ObservableProperty]
    public partial string Name { get; set; } = "";

    [ObservableProperty]
    public partial bool AllowWindowsShortcuts { get; set; }

    [ObservableProperty]
    public partial SocdMode SocdHorizontal { get; set; }

    [ObservableProperty]
    public partial SocdMode SocdVertical { get; set; }

    [ObservableProperty]
    public partial DirectionsOutput DirectionsOutput { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    public partial bool IsDirty { get; set; }

    /// <summary>Mensaje informativo (p. ej. "W se movió de Cruceta ↑ a A").</summary>
    [ObservableProperty]
    public partial string? Notice { get; set; }

    partial void OnNameChanged(string value) => Changed();
    partial void OnAllowWindowsShortcutsChanged(bool value) => Changed();
    partial void OnSocdHorizontalChanged(SocdMode value) => Changed();
    partial void OnSocdVerticalChanged(SocdMode value) => Changed();
    partial void OnDirectionsOutputChanged(DirectionsOutput value) => Changed();

    /// <summary>Construye el perfil con lo que hay ahora en el editor.</summary>
    public Profile Build() => new()
    {
        Name = Name.Trim(),
        AllowWindowsShortcuts = AllowWindowsShortcuts,
        Socd = new SocdSettings { Horizontal = SocdHorizontal, Vertical = SocdVertical },
        DirectionsOutput = DirectionsOutput,
        Bindings = Rows.SelectMany(r => r.Keys.Select(k => new KeyBinding(k, r.Button))).ToList(),
    };

    /// <summary>
    /// Asigna una tecla capturada a un botón. Si la tecla ya estaba en otro botón de ESTE perfil,
    /// se mueve (una tecla solo puede tener un botón). Otros perfiles no importan.
    /// </summary>
    public void AddKey(BindingRowViewModel row, ushort keyCode)
    {
        var name = KeyCodes.GetName(keyCode);

        if (row.Keys.Contains(name))
        {
            Notice = $"«{name}» ya estaba asignada a {row.Label}.";
            return;
        }

        var previous = Rows.FirstOrDefault(r => r != row && r.Keys.Contains(name));
        if (previous is not null)
        {
            previous.Keys.Remove(name);
            Notice = $"«{name}» se movió de {previous.Label} a {row.Label}.";
        }
        else
        {
            Notice = $"«{name}» → {row.Label}.";
        }

        row.Keys.Add(name);
        Changed();
    }

    internal void RequestCapture(BindingRowViewModel row) => _main.BeginKeyCapture(row);

    internal void Changed()
    {
        if (_loading) return;
        IsDirty = true;
        Validate();
    }

    private void Validate()
    {
        Errors.Clear();
        foreach (var error in ProfileValidator.Validate(Build())) Errors.Add(error);
        OnPropertyChanged(nameof(HasErrors));
        SaveCommand.NotifyCanExecuteChanged();
    }

    private bool CanSave() => IsDirty && Errors.Count == 0;

    [RelayCommand(CanExecute = nameof(CanSave))]
    private void Save() => _main.SaveProfile(this);

    [RelayCommand]
    private void Revert() => _main.RevertEditor();
}

/// <summary>Una fila del editor: un botón del mando y las teclas que lo activan.</summary>
public sealed partial class BindingRowViewModel(ProfileEditorViewModel editor, ControllerButton button, string label) : ObservableObject
{
    public ControllerButton Button { get; } = button;

    public string Label { get; } = label;

    public ObservableCollection<string> Keys { get; } = [];

    [RelayCommand]
    private void AddKey() => editor.RequestCapture(this);

    [RelayCommand]
    private void RemoveKey(string key)
    {
        if (Keys.Remove(key)) editor.Changed();
    }

    [RelayCommand]
    private void Clear()
    {
        if (Keys.Count == 0) return;
        Keys.Clear();
        editor.Changed();
    }
}
