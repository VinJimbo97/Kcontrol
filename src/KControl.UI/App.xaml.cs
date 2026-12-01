using System.Windows;
using System.Windows.Threading;
using KControl.Input.Interception;
using KControl.Output.ViGEm;
using KControl.UI.Services;
using KControl.UI.ViewModels;

namespace KControl.UI;

/// <summary>
/// Arranque y cierre de la app: una sola instancia, motor, ventana y bandeja del sistema.
/// </summary>
public partial class App : Application
{
    // Un "mutex con nombre" es un objeto del sistema que solo un proceso puede poseer a la vez.
    // Si ya existe, otra copia de KControl está abierta: dos copias capturando duplicarían cada tecla.
    private const string SingleInstanceName = @"Local\KControl.SingleInstance";

    private Mutex? _singleInstance;
    private KControlEngine? _engine;
    private TrayIcon? _tray;
    private MainViewModel? _viewModel;
    private MainWindow? _window;
    private bool _balloonShown;

    /// <summary>True cuando el usuario eligió "Salir" (la X de la ventana solo la oculta).</summary>
    public bool IsExiting { get; private set; }

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        _singleInstance = new Mutex(initiallyOwned: true, SingleInstanceName, out var createdNew);
        if (!createdNew && e.Args.Contains("--wait-for-previous"))
        {
            // "Reiniciar KControl": la copia anterior se está cerrando; esperamos a que suelte el mutex.
            try
            {
                createdNew = _singleInstance.WaitOne(TimeSpan.FromSeconds(10));
            }
            catch (AbandonedMutexException)
            {
                createdNew = true; // la anterior terminó sin soltarlo: ahora es nuestro
            }
        }

        if (!createdNew)
        {
            MessageBox.Show("KControl ya está abierto. Búscalo en la bandeja del sistema (junto al reloj).",
                "KControl", MessageBoxButton.OK, MessageBoxImage.Information);
            _singleInstance.Dispose();
            _singleInstance = null;
            Shutdown();
            return;
        }

        ConfigureForLowLatency();

        DispatcherUnhandledException += OnUnhandledUiException;
        AppDomain.CurrentDomain.UnhandledException += (_, args) =>
        {
            Log.Error("Excepción no controlada", args.ExceptionObject as Exception);
            _engine?.Dispose(); // pase lo que pase: soltar los teclados
        };

        Log.Info($"KControl {AppPaths.Version} {(AppPaths.IsPortable ? "portable" : "instalado")} · datos en {AppPaths.DataDirectory}");

        string? startupError = null;
        var startupFailure = StartupFailure.None;
        try
        {
            _engine = KControlEngine.Start();
            Log.Info("Motor iniciado.");
        }
        catch (Exception ex) when (ex is InterceptionNotAvailableException or VirtualControllerNotAvailableException)
        {
            startupError = ex.Message;
            startupFailure = ex is InterceptionNotAvailableException ? StartupFailure.Interception : StartupFailure.ViGEm;
            Log.Error("No se pudo iniciar el motor", ex);
        }

        _viewModel = new MainViewModel(_engine, startupError, startupFailure);
        _tray = new TrayIcon(ShowWindow, () => _viewModel.ToggleGameModeCommand.Execute(null), ExitApp);
        _window = new MainWindow { DataContext = _viewModel };
        _window.Closing += OnWindowClosing;

        _viewModel.StateChanged += UpdateStateVisuals;
        UpdateStateVisuals(_viewModel.State);

        // "--tray": arrancar escondido en la bandeja (lo usa "Iniciar con Windows"). Si hay un error, mostrar igual.
        if (e.Args.Contains("--tray") && _engine is not null)
        {
            _balloonShown = true;
            _tray.ShowBalloon("KControl está listo", "Sigue en la bandeja del sistema. Doble clic en el icono para abrirlo.");
        }
        else
        {
            _window.Show();
        }

        _ = RunEventLoopAsync();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _viewModel?.Shutdown();
        _tray?.Dispose();
        _engine?.Dispose(); // para la captura y desconecta los mandos
        _singleInstance?.ReleaseMutex();
        _singleInstance?.Dispose();
        Log.Info("App cerrada.");
        base.OnExit(e);
    }

    /// <summary>Ajustes del proceso para que el hilo de input responda lo antes posible.</summary>
    private static void ConfigureForLowLatency()
    {
        // 1. Que Windows no nos ralentice al estar en segundo plano / en la bandeja (EcoQoS).
        var throttlingOff = KControl.Input.Windows.PowerThrottling.DisableForCurrentProcess();

        // 2. Prioridad del proceso "Alta": combinada con la prioridad "Highest" del hilo de input,
        //    el planificador de Windows lo atiende antes que a casi cualquier otra cosa cuando llega
        //    una tecla. Es seguro porque ese hilo pasa casi todo el tiempo DORMIDO esperando al driver.
        try
        {
            System.Diagnostics.Process.GetCurrentProcess().PriorityClass = System.Diagnostics.ProcessPriorityClass.High;
        }
        catch (System.ComponentModel.Win32Exception ex)
        {
            Log.Error("No se pudo subir la prioridad del proceso", ex);
        }

        // 3. Recolector de basura en modo "baja latencia sostenida": evita las pausas largas (bloqueantes)
        //    de la generación 2. Una pausa del GC congela TODOS los hilos .NET, también el de input.
        System.Runtime.GCSettings.LatencyMode = System.Runtime.GCLatencyMode.SustainedLowLatency;

        Log.Info($"Baja latencia: power throttling desactivado={throttlingOff}, prioridad=High, GC=SustainedLowLatency.");
    }

    private async Task RunEventLoopAsync()
    {
        try
        {
            await _viewModel!.RunEventLoopAsync();
        }
        catch (Exception ex)
        {
            Log.Error("El bucle de eventos terminó con error", ex);
        }
    }

    private void UpdateStateVisuals(AppState state)
    {
        _tray?.SetState(state);
        if (_window is not null && _tray is not null) _window.Icon = _tray.GetWindowIcon(state);
    }

    private void OnWindowClosing(object? sender, System.ComponentModel.CancelEventArgs e)
    {
        if (IsExiting) return;

        // La X no cierra: la app sigue en la bandeja (los mandos siguen funcionando mientras juegas).
        e.Cancel = true;
        _window!.Hide();
        if (!_balloonShown)
        {
            _balloonShown = true;
            _tray?.ShowBalloon("KControl sigue funcionando",
                "Está en la bandeja del sistema. Clic derecho en el icono → Salir para cerrarlo del todo.");
        }
    }

    private void ShowWindow()
    {
        if (_window is null) return;
        _window.Show();
        if (_window.WindowState == WindowState.Minimized) _window.WindowState = WindowState.Normal;
        _window.Activate();
    }

    public void ExitApp()
    {
        IsExiting = true;
        _window?.Close();
        Shutdown();
    }

    private void OnUnhandledUiException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        Log.Error("Error no controlado en la interfaz", e.Exception);
        MessageBox.Show($"Ocurrió un error inesperado:\n\n{e.Exception.Message}\n\nDetalles en {Log.FilePath}",
            "KControl", MessageBoxButton.OK, MessageBoxImage.Error);
        e.Handled = true; // la app sigue viva (y los teclados siguen funcionando)
    }
}
