using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Media;
using System.Windows;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using KControl.Core.Input;
using KControl.Core.Mapping;
using KControl.Core.Players;
using KControl.Core.Profiles;
using KControl.UI.Services;

namespace KControl.UI.ViewModels;

/// <summary>Qué driver falló al arrancar (para mostrar la ayuda adecuada).</summary>
public enum StartupFailure
{
    None,
    Interception,
    ViGEm,
}

/// <summary>
/// Cerebro de la ventana. Todo lo de aquí corre en el hilo de la UI: los eventos del hilo de input
/// llegan por el canal del motor y se vacían en <see cref="DrainEngineEvents"/>.
/// </summary>
public sealed partial class MainViewModel : ObservableObject
{
    /// <summary>
    /// Cada cuánto la UI vacía el canal del motor (~60 veces por segundo). Para la vista sobra; y como la
    /// UI no se queda esperando en el canal, el hilo de input nunca tiene que despertarla.
    /// </summary>
    private static readonly TimeSpan EventPollInterval = TimeSpan.FromMilliseconds(16);

    /// <summary>Tiempo que el indicador de actividad de un teclado sigue encendido tras una tecla.</summary>
    private static readonly TimeSpan ActivityGlow = TimeSpan.FromMilliseconds(250);

    private readonly KControlEngine? _engine;
    private readonly DispatcherTimer _timer;
    private readonly DispatcherTimer _eventTimer;
    private readonly List<long> _recentLatencies = [];
    private PlayerViewModel? _identifyingPlayer;
    private BindingRowViewModel? _captureRow;
    private bool _syncingGameMode;
    private bool _latencyDirty;

    private readonly StartupFailure _startupFailure;

    public MainViewModel(KControlEngine? engine, string? startupError, StartupFailure startupFailure = StartupFailure.None)
    {
        _engine = engine;
        StartupError = startupError;
        _startupFailure = startupFailure;
        RefreshDriverStatus();

        for (var slot = 0; slot < KControlEngine.MaxPlayers; slot++) Players.Add(new PlayerViewModel(this, slot));

        _syncingGameMode = true;
        IsGameModeEnabled = engine?.GameModeEnabled ?? false;
        _syncingGameMode = false;

        StatusMessage = engine is null
            ? "No se pudo iniciar: revisa el mensaje de arriba."
            : "Listo. Pulsa «Asignar teclado» en un jugador para empezar.";

        ReloadProfiles();
        RefreshKeyboards();
        RestorePlayers();

        // Un solo temporizador para lo "visual": apagar indicadores de actividad y refrescar la latencia.
        _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(100) };
        _timer.Tick += (_, _) => OnTimer();
        _timer.Start();

        _eventTimer = new DispatcherTimer(DispatcherPriority.Normal) { Interval = EventPollInterval };
        _eventTimer.Tick += (_, _) => DrainEngineEvents();
        if (engine is not null) _eventTimer.Start();
    }

    /// <summary>Para la bandeja del sistema y el icono de la ventana.</summary>
    public event Action<AppState>? StateChanged;

    public AppState State => _engine is null ? AppState.Error : IsGameModeEnabled ? AppState.Active : AppState.Paused;

    public string? StartupError { get; }

    public bool IsEngineAvailable => _engine is not null;

    public string WindowTitle => $"KControl {AppPaths.Version}{(AppPaths.IsPortable ? " · portable" : "")}";

    // ------------------------------------------------------------------ drivers (si no se pudo iniciar)

    [ObservableProperty]
    public partial string InterceptionStatus { get; set; } = "";

    [ObservableProperty]
    public partial string ViGEmStatus { get; set; } = "";

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(InstallInterceptionCommand))]
    public partial bool CanInstallInterception { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(InstallViGEmCommand))]
    public partial bool CanInstallViGEm { get; set; }

    /// <summary>Qué hacer a continuación (p. ej. "reinicia el PC").</summary>
    [ObservableProperty]
    public partial string? DriverHint { get; set; }

    private void RefreshDriverStatus()
    {
        var interceptionInstalled = Drivers.IsInterceptionInstalled;
        var vigemInstalled = Drivers.IsViGEmInstalled;

        InterceptionStatus = _startupFailure != StartupFailure.Interception ? "✔ Funcionando"
            : !interceptionInstalled ? "✖ No instalado"
            : "⚠ Instalado, pero no responde: reinicia el PC (o falta interception.dll junto a KControl.exe)";

        ViGEmStatus = _startupFailure == StartupFailure.None ? "✔ Funcionando"
            : !vigemInstalled ? "✖ No instalado"
            : _startupFailure == StartupFailure.ViGEm ? "⚠ Instalado, pero no responde: prueba a reiniciar KControl o el PC"
            : "✔ Instalado";

        CanInstallInterception = !interceptionInstalled && File.Exists(Drivers.InterceptionInstaller);
        CanInstallViGEm = !vigemInstalled && Drivers.ViGEmInstaller is not null;

        if (StartupError is not null && !CanInstallInterception && !CanInstallViGEm && (!interceptionInstalled || !vigemInstalled))
        {
            DriverHint = "No se encontraron los instaladores en la carpeta Drivers. Descárgalos a mano (ver README).";
        }
    }

    [RelayCommand(CanExecute = nameof(CanInstallInterception))]
    private async Task InstallInterception()
    {
        DriverHint = "Instalando Interception… acepta el aviso de Windows (UAC).";
        var ok = await Drivers.InstallInterceptionAsync();
        RefreshDriverStatus();
        DriverHint = ok && Drivers.IsInterceptionInstalled
            ? "✔ Interception instalado. REINICIA EL PC para activarlo y vuelve a abrir KControl."
            : "No se instaló Interception (¿cancelaste el aviso de Windows?). Detalles en el log.";
    }

    [RelayCommand(CanExecute = nameof(CanInstallViGEm))]
    private async Task InstallViGEm()
    {
        DriverHint = "Abriendo el instalador de ViGEmBus… acepta el aviso de Windows y sigue su asistente.";
        await Drivers.InstallViGEmAsync();
        RefreshDriverStatus();
        DriverHint = Drivers.IsViGEmInstalled
            ? "✔ ViGEmBus instalado. Pulsa «Reiniciar KControl»."
            : "No se instaló ViGEmBus. Detalles en el log.";
    }

    [RelayCommand]
    private void RestartApp()
    {
        Drivers.RestartApp();
        ((App)Application.Current).ExitApp();
    }

    public string PanicHotkey => InputRouter.PanicHotkey;

    public string GameModeHotkey => InputRouter.GameModeHotkey;

    public string ProfilesDirectory => AppPaths.ProfilesDirectory;

    public ObservableCollection<PlayerViewModel> Players { get; } = [];

    public ObservableCollection<KeyboardViewModel> Keyboards { get; } = [];

    public ObservableCollection<ProfileItemViewModel> Profiles { get; } = [];

    public ObservableCollection<ProfileItemViewModel> ValidProfiles { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(GameModeText), nameof(ToggleGameModeText), nameof(State))]
    public partial bool IsGameModeEnabled { get; set; }

    public string GameModeText => _engine is null ? "SIN DRIVERS" : IsGameModeEnabled ? "MODO JUEGO ACTIVO" : "MODO JUEGO PAUSADO";

    public string ToggleGameModeText => IsGameModeEnabled ? "Pausar" : "Activar";

    [ObservableProperty]
    public partial string StatusMessage { get; set; } = "";

    [ObservableProperty]
    public partial string LatencyText { get; set; } = "";

    [ObservableProperty]
    public partial bool IsOverlayVisible { get; set; }

    [ObservableProperty]
    public partial string OverlayTitle { get; set; } = "";

    [ObservableProperty]
    public partial string OverlayText { get; set; } = "";

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(DuplicateProfileCommand), nameof(DeleteProfileCommand))]
    public partial ProfileItemViewModel? SelectedProfile { get; set; }

    [ObservableProperty]
    public partial ProfileEditorViewModel? Editor { get; set; }

    // ------------------------------------------------------------------ eventos del motor

    /// <summary>
    /// Vacía los eventos que dejó el hilo de input (con <c>TryRead</c>, sin <c>await</c>: ver
    /// <see cref="KControlEngine"/>) y actualiza los indicadores de actividad. Lo llama un temporizador.
    /// </summary>
    private void DrainEngineEvents()
    {
        if (_engine is null) return;

        while (_engine.Events.TryRead(out var ev))
        {
            try
            {
                Handle(ev);
            }
            catch (Exception ex)
            {
                Log.Error("Error procesando un evento del motor", ex);
                StatusMessage = $"Error: {ex.Message}";
            }
        }

        UpdateActivityIndicators();
    }

    private void UpdateActivityIndicators()
    {
        foreach (var keyboard in Keyboards)
        {
            var last = _engine!.GetLastKeyTimestamp(keyboard.DeviceId);
            var active = last != 0 && Stopwatch.GetElapsedTime(last) < ActivityGlow;
            if (keyboard.IsActive != active) keyboard.IsActive = active;
        }
    }

    private void Handle(in EngineEvent ev)
    {
        switch (ev.Kind)
        {
            case EngineEventKind.ControllerUpdated:
                foreach (var player in Players)
                {
                    if (player.DeviceId == ev.DeviceId) player.Buttons.Update(ev.Buttons);
                }
                RecordLatency(ev.LatencyTicks);
                break;

            case EngineEventKind.KeyboardIdentified:
                OnKeyboardIdentified(ev.DeviceId);
                break;

            case EngineEventKind.KeyCaptured:
                OnKeyCaptured(ev.KeyCode);
                break;

            case EngineEventKind.Panic:
                HideOverlay(); // el router ya canceló identificación y captura
                _identifyingPlayer = null;
                _captureRow = null;
                SyncGameMode();
                foreach (var player in Players) player.Buttons.Update(default);
                StatusMessage = $"¡PÁNICO! Teclados liberados y botones soltados. {GameModeHotkey} para volver al modo juego.";
                SystemSounds.Hand.Play();
                break;

            case EngineEventKind.GameModeToggled:
                SyncGameMode();
                if (!IsGameModeEnabled) foreach (var player in Players) player.Buttons.Update(default);
                StatusMessage = IsGameModeEnabled
                    ? $"Modo juego ACTIVADO con {GameModeHotkey}."
                    : $"Modo juego PAUSADO con {GameModeHotkey}: los teclados vuelven a ser teclados.";
                (IsGameModeEnabled ? SystemSounds.Asterisk : SystemSounds.Exclamation).Play();
                break;
        }
    }

    private void SyncGameMode()
    {
        _syncingGameMode = true;
        IsGameModeEnabled = _engine?.GameModeEnabled ?? false;
        _syncingGameMode = false;
        StateChanged?.Invoke(State);
    }

    partial void OnIsGameModeEnabledChanged(bool value)
    {
        if (_syncingGameMode || _engine is null) return;
        _engine.GameModeEnabled = value;
        if (!value) foreach (var player in Players) player.Buttons.Update(default);
        StatusMessage = value ? "Modo juego activado." : "Modo juego pausado: los teclados vuelven a ser teclados.";
        StateChanged?.Invoke(State);
    }

    [RelayCommand]
    private void ToggleGameMode()
    {
        if (_engine is not null) IsGameModeEnabled = !IsGameModeEnabled;
    }

    // ------------------------------------------------------------------ jugadores

    public void BeginIdentify(PlayerViewModel player)
    {
        if (_engine is null) return;
        if (ValidProfiles.Count == 0)
        {
            StatusMessage = "No hay ningún perfil válido. Crea uno en la pestaña Perfiles.";
            return;
        }

        CancelOverlay();
        _identifyingPlayer = player;
        _engine.IdentifyNewKeyboards = true;
        ShowOverlay(
            $"{player.Title}: pulsa una tecla en SU teclado",
            "Cualquier tecla excepto Ctrl, Alt o Win. Esa tecla no llegará a Windows.\n" +
            "Si ese teclado ya es de otro jugador, quítaselo primero.");
    }

    private void OnKeyboardIdentified(int deviceId)
    {
        _engine!.IdentifyNewKeyboards = false;
        var player = _identifyingPlayer;
        _identifyingPlayer = null;
        HideOverlay();

        if (player is null)
        {
            _engine.ReleaseDevice(deviceId); // se canceló justo a la vez: devolver el teclado
            return;
        }

        player.SuppressProfileApply = true;
        player.SelectedProfile ??= ValidProfiles.FirstOrDefault();
        player.SuppressProfileApply = false;

        var profile = player.SelectedProfile?.Profile;
        if (profile is null)
        {
            _engine.ReleaseDevice(deviceId);
            StatusMessage = "No hay perfil válido para asignar.";
            return;
        }

        try
        {
            _engine.AssignPlayer(player.Slot, deviceId, profile);
        }
        catch (Exception ex)
        {
            _engine.ReleaseDevice(deviceId);
            Log.Error($"No se pudo asignar el teclado {deviceId} al {player.Title}", ex);
            StatusMessage = $"No se pudo asignar: {ex.Message}";
            return;
        }

        SyncPlayersFromEngine();
        SavePlayers();
        StatusMessage = $"Teclado {deviceId} → {player.Title} con el perfil «{profile.Name}».";
    }

    public void UnassignPlayer(PlayerViewModel player)
    {
        if (_engine is null) return;
        _engine.UnassignPlayer(player.Slot);
        SyncPlayersFromEngine();
        SavePlayers();
        StatusMessage = $"{player.Title} ya no tiene teclado (su mando se desconectó).";
    }

    /// <summary>El jugador eligió otro perfil en el desplegable.</summary>
    public void ApplyPlayerProfile(PlayerViewModel player)
    {
        if (_engine is null || player.SelectedProfile?.Profile is not { } profile) return;

        try
        {
            if (player.DeviceId is { } device)
            {
                _engine.AssignPlayer(player.Slot, device, profile);
            }
            else if (_engine.IsWaitingForReconnect(player.Slot))
            {
                _engine.SetPendingProfile(player.Slot, profile); // se usará cuando vuelva su teclado
            }
            else
            {
                return;
            }
            SavePlayers();
            StatusMessage = $"{player.Title} ahora usa «{profile.Name}».";
        }
        catch (Exception ex)
        {
            Log.Error($"No se pudo aplicar el perfil a {player.Title}", ex);
            StatusMessage = $"No se pudo aplicar el perfil: {ex.Message}";
        }
    }

    // ------------------------------------------------------------------ jugadores entre sesiones (players.json)

    // Jugadores guardados que no se pudieron restaurar al arrancar (p. ej. su teclado no estaba enchufado):
    // se siguen guardando mientras nadie ocupe su slot ni su teclado (ver PlayerRestorer.Merge).
    private IReadOnlyList<SavedPlayer> _unrestoredPlayers = [];

    // Hasta que se lee players.json no se escribe: si no, el primer ReloadProfiles lo vaciaría.
    private bool _playersRestored;

    /// <summary>
    /// Al arrancar: vuelve a asignar a cada jugador su teclado y su perfil de la última sesión, solo si no hay
    /// ambigüedad (ver <see cref="PlayerRestorer"/>). El resto se asigna a mano como siempre.
    /// </summary>
    private void RestorePlayers()
    {
        if (_engine is null) return;

        IReadOnlyList<SavedPlayer> saved;
        try
        {
            saved = PlayerStore.Load(AppPaths.PlayersFile);
        }
        catch (Exception ex) when (ex is FormatException or IOException or UnauthorizedAccessException)
        {
            Log.Error("No se pudo leer players.json (los jugadores se asignan a mano)", ex);
            _playersRestored = true;
            return;
        }

        var restoredSlots = new List<int>();
        var restores = PlayerRestorer.Resolve(saved, _engine.GetKeyboards(), KControlEngine.MaxPlayers,
            file => FindValidProfile(file) is not null);
        foreach (var restore in restores)
        {
            var player = Players[restore.Slot];
            var item = FindValidProfile(restore.ProfileFile)!;
            try
            {
                _engine.AssignPlayer(restore.Slot, restore.DeviceId, item.Profile!);
            }
            catch (Exception ex)
            {
                Log.Error($"No se pudo restaurar el {player.Title} (teclado {restore.DeviceId})", ex);
                continue;
            }

            player.SuppressProfileApply = true;
            player.SelectedProfile = item;
            player.SuppressProfileApply = false;
            restoredSlots.Add(restore.Slot);
            Log.Info($"{player.Title} restaurado: teclado {restore.DeviceId}, perfil {restore.ProfileFile}.");
        }

        _unrestoredPlayers = saved.Where(p => !restoredSlots.Contains(p.Slot)).ToList();
        _playersRestored = true;
        SyncPlayersFromEngine();

        if (restoredSlots.Count > 0)
        {
            var names = string.Join(", ", restoredSlots.Select(s => Players[s].Title));
            StatusMessage = $"Restaurados de la última sesión: {names}.";
        }
    }

    private ProfileItemViewModel? FindValidProfile(string fileName) =>
        ValidProfiles.FirstOrDefault(p => string.Equals(p.FileName, fileName, StringComparison.OrdinalIgnoreCase));

    /// <summary>Guarda qué teclado (HardwareId) y qué perfil tiene cada jugador. Se llama tras cada cambio.</summary>
    private void SavePlayers()
    {
        if (_engine is null || !_playersRestored) return;

        var current = new List<SavedPlayer>();
        foreach (var player in Players)
        {
            if (_engine.GetPlayerHardwareId(player.Slot) is { } hardwareId && player.SelectedProfile is { } profile)
            {
                current.Add(new SavedPlayer(player.Slot, hardwareId, profile.FileName));
            }
        }

        var merged = PlayerRestorer.Merge(current, _unrestoredPlayers);
        _unrestoredPlayers = merged.Where(p => !current.Contains(p)).ToList();
        try
        {
            PlayerStore.Save(AppPaths.PlayersFile, merged);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Error("No se pudo guardar players.json", ex);
        }
    }

    /// <summary>Copia al ViewModel qué teclado tiene cada jugador según el motor (la fuente de verdad).</summary>
    private void SyncPlayersFromEngine()
    {
        foreach (var player in Players)
        {
            var device = _engine?.GetPlayerDevice(player.Slot);
            var waiting = _engine?.IsWaitingForReconnect(player.Slot) ?? false;
            player.DeviceId = device;
            player.IsWaitingForReconnect = waiting;
            if (device is null) player.Buttons.Update(default);

            var keyboard = Keyboards.FirstOrDefault(k => k.DeviceId == device);
            if (waiting)
            {
                player.KeyboardLabel = "⚠ Teclado desconectado";
                player.KeyboardDetail = "Vuelve a enchufarlo y se recupera solo (su mando sigue conectado).";
            }
            else
            {
                player.KeyboardLabel = device is null ? "Sin teclado" : $"Teclado {device}";
                player.KeyboardDetail = keyboard?.Model;
            }
        }

        foreach (var keyboard in Keyboards)
        {
            keyboard.PlayerLabel = Players.FirstOrDefault(p => p.DeviceId == keyboard.DeviceId)?.Title;
        }
    }

    // ------------------------------------------------------------------ teclados

    [RelayCommand]
    private void RefreshKeyboards()
    {
        if (_engine is null) return;

        Keyboards.Clear();
        foreach (var device in _engine.GetKeyboards()) Keyboards.Add(new KeyboardViewModel(device));
        SyncPlayersFromEngine();
    }

    private int _timerTicks;

    /// <summary>Cada 0,5 s: ¿se desenchufó o reenchufó algún teclado?</summary>
    private void CheckDevices()
    {
        if (_engine is null) return;

        IReadOnlyList<PlayerDeviceChange> changes;
        IReadOnlyList<KeyboardDevice> devices;
        bool listChanged;
        try
        {
            changes = _engine.CheckDevices(out devices, out listChanged);
        }
        catch (Exception ex)
        {
            Log.Error("Error revisando teclados", ex);
            return;
        }

        if (listChanged)
        {
            Keyboards.Clear();
            foreach (var device in devices) Keyboards.Add(new KeyboardViewModel(device));
        }

        foreach (var change in changes)
        {
            var title = Players[change.Slot].Title;
            if (change.Kind == PlayerDeviceChangeKind.Disconnected)
            {
                StatusMessage = $"⚠ {title}: su teclado se desconectó. Botones soltados; su mando sigue conectado esperando que vuelva.";
                SystemSounds.Exclamation.Play();
            }
            else
            {
                StatusMessage = $"{title}: teclado reconectado (ahora es el Teclado {change.DeviceId}).";
                SystemSounds.Asterisk.Play();
            }
        }

        if (listChanged || changes.Count > 0) SyncPlayersFromEngine();
    }

    private int _reportedInputErrors;

    /// <summary>
    /// Si el hilo de input tuvo errores nuevos, registrarlos y avisar. Cada error dejó pasar su tecla a
    /// Windows (para no bloquear el teclado), así que el mando no se movió: el usuario debe saberlo.
    /// </summary>
    private void CheckInputErrors()
    {
        if (_engine is null) return;
        var count = _engine.InputErrorCount;
        if (count == _reportedInputErrors) return;

        var added = count - _reportedInputErrors;
        _reportedInputErrors = count;
        Log.Error($"Hilo de input: {added} error(es) nuevo(s), {count} en total", _engine.LastInputError);
        StatusMessage = $"⚠ Error procesando teclas ({count} en total): esas teclas pasaron a Windows sin mover el mando. " +
                        $"Detalles en {Log.FilePath}";
    }

    private bool _schedulingLogged;

    private void LogInputThreadSchedulingOnce()
    {
        if (_schedulingLogged || _engine is null || _engine.InputThreadScheduling.Length == 0) return;
        _schedulingLogged = true;
        Log.Info($"Hilo de input: {_engine.InputThreadScheduling}");
    }

    private void OnTimer()
    {
        if (++_timerTicks % 5 == 0) CheckDevices();
        CheckInputErrors();
        LogInputThreadSchedulingOnce();

        if (_latencyDirty)
        {
            _latencyDirty = false;
            var sorted = _recentLatencies.Order().ToList();
            var median = sorted[sorted.Count / 2] * 1_000_000.0 / Stopwatch.Frequency;
            var max = sorted[^1] * 1_000_000.0 / Stopwatch.Frequency;
            LatencyText = $"Latencia (últimos {sorted.Count}): mediana {median:F0} µs · máx {max:F0} µs";
        }
    }

    private void RecordLatency(long ticks)
    {
        if (_recentLatencies.Count == 200) _recentLatencies.RemoveAt(0);
        _recentLatencies.Add(ticks);
        _latencyDirty = true;
    }

    // ------------------------------------------------------------------ perfiles

    private bool _skipDiscardConfirm;
    private bool _revertingSelection;

    partial void OnSelectedProfileChanged(ProfileItemViewModel? oldValue, ProfileItemViewModel? newValue)
    {
        if (_revertingSelection) return;

        // El usuario hizo clic en otro perfil teniendo cambios sin guardar: preguntar.
        if (!_skipDiscardConfirm && !ConfirmDiscardEditorChanges())
        {
            // Volver a seleccionar el anterior DESPUÉS de que la lista termine su propio cambio.
            _revertingSelection = true;
            Dispatcher.CurrentDispatcher.BeginInvoke(() =>
            {
                SelectedProfile = oldValue;
                _revertingSelection = false;
            });
            return;
        }

        Editor = newValue?.Profile is { } profile ? new ProfileEditorViewModel(this, profile, newValue.FilePath) : null;
    }

    /// <summary>Cambia la selección por código (ya confirmado o sin cambios que perder).</summary>
    private void SelectProfileWithoutConfirm(ProfileItemViewModel? item)
    {
        _skipDiscardConfirm = true;
        SelectedProfile = item;
        _skipDiscardConfirm = false;
    }

    /// <summary>Al cambiar de perfil en la lista con cambios sin guardar, pregunta antes.</summary>
    public bool ConfirmDiscardEditorChanges()
    {
        if (Editor is not { IsDirty: true }) return true;
        return MessageBox.Show(
            $"El perfil «{Editor.Name}» tiene cambios sin guardar. ¿Descartarlos?",
            "KControl", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes;
    }

    private void ReloadProfiles(string? selectPath = null)
    {
        var dir = AppPaths.ProfilesDirectory;
        try
        {
            ProfileLibrary.EnsureDefaults(dir);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Error("No se pudo crear el perfil de ejemplo", ex);
        }

        Profiles.Clear();
        ValidProfiles.Clear();
        foreach (var result in ProfileLibrary.LoadAll(dir))
        {
            var item = new ProfileItemViewModel(result);
            Profiles.Add(item);
            if (item.IsValid) ValidProfiles.Add(item);
        }

        // Los jugadores apuntan a objetos viejos: re-enlazar por archivo (y reaplicar si cambió el contenido).
        foreach (var player in Players)
        {
            var path = player.SelectedProfile?.FilePath;
            var match = ValidProfiles.FirstOrDefault(p => p.FilePath == path) ?? ValidProfiles.FirstOrDefault();
            player.SuppressProfileApply = player.DeviceId is null;
            player.SelectedProfile = match;
            player.SuppressProfileApply = false;
        }
        SavePlayers(); // un perfil borrado o renombrado cambia el archivo de algún jugador

        var toSelect = selectPath ?? SelectedProfile?.FilePath;
        SelectProfileWithoutConfirm(Profiles.FirstOrDefault(p => p.FilePath == toSelect) ?? Profiles.FirstOrDefault());
    }

    public void SaveProfile(ProfileEditorViewModel editor)
    {
        var profile = editor.Build();
        try
        {
            var path = ProfileLibrary.Save(profile, AppPaths.ProfilesDirectory, editor.FilePath);
            ReloadProfiles(path);
            StatusMessage = $"Perfil «{profile.Name}» guardado. Los jugadores que lo usan ya tienen los cambios.";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Error("No se pudo guardar el perfil", ex);
            StatusMessage = $"No se pudo guardar: {ex.Message}";
        }
    }

    public void RevertEditor()
    {
        if (SelectedProfile?.Profile is { } profile)
        {
            Editor = new ProfileEditorViewModel(this, profile, SelectedProfile.FilePath);
        }
        else
        {
            Editor = null;
        }
    }

    [RelayCommand]
    private void NewProfile()
    {
        if (!ConfirmDiscardEditorChanges()) return;
        SelectProfileWithoutConfirm(null);
        Editor = new ProfileEditorViewModel(this, DefaultProfiles.FightingWasd("Nuevo perfil"), filePath: null);
        StatusMessage = "Perfil nuevo (basado en el de ejemplo). Cambia lo que quieras y pulsa Guardar.";
    }

    private bool HasSelectedProfile() => SelectedProfile is not null;

    [RelayCommand(CanExecute = nameof(HasSelectedProfile))]
    private void DuplicateProfile()
    {
        if (SelectedProfile?.Profile is not { } profile || !ConfirmDiscardEditorChanges()) return;

        var copy = ProfileSerializer.Deserialize(ProfileSerializer.Serialize(profile)); // copia profunda
        copy.Name = $"{profile.Name} (copia)";
        SelectProfileWithoutConfirm(null);
        Editor = new ProfileEditorViewModel(this, copy, filePath: null);
        StatusMessage = "Copia creada. Pulsa Guardar para crear el archivo.";
    }

    [RelayCommand(CanExecute = nameof(HasSelectedProfile))]
    private void DeleteProfile()
    {
        if (SelectedProfile is not { } item) return;

        var users = Players.Where(p => p.HasKeyboard && p.SelectedProfile?.FilePath == item.FilePath).Select(p => p.Title).ToList();
        var warning = users.Count > 0 ? $"\n\nLo usan: {string.Join(", ", users)} (pasarán a usar otro perfil)." : "";
        if (MessageBox.Show($"¿Borrar el perfil «{item.Name}» ({item.FileName})?{warning}", "KControl",
                MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes)
        {
            return;
        }

        ProfileLibrary.Delete(item.FilePath);
        SelectProfileWithoutConfirm(null);
        ReloadProfiles();
        StatusMessage = $"Perfil «{item.Name}» borrado.";
    }

    [RelayCommand]
    private void OpenProfilesFolder()
    {
        Directory.CreateDirectory(ProfilesDirectory);
        Process.Start(new ProcessStartInfo("explorer.exe", ProfilesDirectory) { UseShellExecute = true });
    }

    [RelayCommand]
    private void ReloadProfilesFromDisk()
    {
        if (!ConfirmDiscardEditorChanges()) return;
        ReloadProfiles();
        StatusMessage = "Perfiles recargados desde la carpeta.";
    }

    // ------------------------------------------------------------------ captura de teclas (editor)

    public void BeginKeyCapture(BindingRowViewModel row)
    {
        if (_engine is null) return;

        CancelOverlay();
        _captureRow = row;
        _engine.CaptureNextKey = true;
        ShowOverlay(
            $"Pulsa la tecla para «{row.Label}»",
            "En cualquier teclado. La tecla no llegará a Windows.");
    }

    private void OnKeyCaptured(ushort keyCode)
    {
        var row = _captureRow;
        _captureRow = null;
        HideOverlay();
        if (row is null || Editor is null) return;

        Editor.AddKey(row, keyCode);
    }

    // ------------------------------------------------------------------ overlay

    private void ShowOverlay(string title, string text)
    {
        OverlayTitle = title;
        OverlayText = text;
        IsOverlayVisible = true;
    }

    private void HideOverlay() => IsOverlayVisible = false;

    [RelayCommand]
    private void CancelOverlay()
    {
        if (_engine is not null)
        {
            _engine.IdentifyNewKeyboards = false;
            _engine.CaptureNextKey = false;
        }
        _identifyingPlayer = null;
        _captureRow = null;
        HideOverlay();
    }

    public void Shutdown()
    {
        _timer.Stop();
        _eventTimer.Stop();
    }
}
