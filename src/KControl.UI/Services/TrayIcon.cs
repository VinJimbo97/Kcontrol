using System.Runtime.InteropServices;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Drawing = System.Drawing;
using Forms = System.Windows.Forms;

namespace KControl.UI.Services;

public enum AppState
{
    Active,
    Paused,
    Error,
}

/// <summary>
/// Icono en la bandeja del sistema (junto al reloj). WPF no trae uno propio, así que usamos el
/// NotifyIcon de WinForms. El icono se dibuja en tiempo de ejecución con el color del estado:
/// verde = modo juego activo, gris = pausado, rojo = error.
/// </summary>
public sealed partial class TrayIcon : IDisposable
{
    private readonly Forms.NotifyIcon _notifyIcon;
    private readonly Forms.ToolStripMenuItem _toggleItem;
    private readonly Dictionary<AppState, Drawing.Icon> _icons = new();

    public TrayIcon(Action show, Action toggleGameMode, Action exit)
    {
        _toggleItem = new Forms.ToolStripMenuItem("Pausar modo juego", null, (_, _) => toggleGameMode());

        var menu = new Forms.ContextMenuStrip();
        menu.Items.Add(new Forms.ToolStripMenuItem("Mostrar KControl", null, (_, _) => show()) { Font = new Drawing.Font(menu.Font, Drawing.FontStyle.Bold) });
        menu.Items.Add(_toggleItem);
        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add(new Forms.ToolStripMenuItem("Salir", null, (_, _) => exit()));

        foreach (var state in Enum.GetValues<AppState>()) _icons[state] = DrawIcon(ColorFor(state));

        _notifyIcon = new Forms.NotifyIcon
        {
            ContextMenuStrip = menu,
            Icon = _icons[AppState.Active],
            Text = "KControl",
            Visible = true,
        };
        _notifyIcon.DoubleClick += (_, _) => show();
    }

    public void SetState(AppState state)
    {
        _notifyIcon.Icon = _icons[state];
        _notifyIcon.Text = state switch
        {
            AppState.Active => "KControl · modo juego ACTIVO",
            AppState.Paused => "KControl · modo juego PAUSADO",
            _ => "KControl · error (abre la ventana)",
        };
        _toggleItem.Text = state == AppState.Active ? "Pausar modo juego" : "Activar modo juego";
        _toggleItem.Enabled = state != AppState.Error;
    }

    public void ShowBalloon(string title, string text) =>
        _notifyIcon.ShowBalloonTip(3000, title, text, Forms.ToolTipIcon.Info);

    /// <summary>El mismo icono, como imagen de WPF (para la ventana y la barra de tareas).</summary>
    public ImageSource GetWindowIcon(AppState state) =>
        Imaging.CreateBitmapSourceFromHIcon(_icons[state].Handle, System.Windows.Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());

    public void Dispose()
    {
        // Sin esto el icono se queda "fantasma" en la bandeja hasta que pasas el ratón por encima.
        _notifyIcon.Visible = false;
        _notifyIcon.Dispose();
        foreach (var icon in _icons.Values)
        {
            DestroyIcon(icon.Handle);
            icon.Dispose();
        }
    }

    private static Drawing.Color ColorFor(AppState state) => state switch
    {
        AppState.Active => Drawing.Color.FromArgb(0x10, 0x9C, 0x5B),
        AppState.Paused => Drawing.Color.FromArgb(0x6B, 0x72, 0x80),
        _ => Drawing.Color.FromArgb(0xD1, 0x34, 0x38),
    };

    /// <summary>Cuadrado redondeado de color con una "K" blanca, dibujado con GDI+.</summary>
    private static Drawing.Icon DrawIcon(Drawing.Color color)
    {
        const int size = 32;
        using var bitmap = new Drawing.Bitmap(size, size);
        using (var g = Drawing.Graphics.FromImage(bitmap))
        {
            g.SmoothingMode = Drawing.Drawing2D.SmoothingMode.AntiAlias;
            g.TextRenderingHint = Drawing.Text.TextRenderingHint.AntiAliasGridFit;

            using var path = new Drawing.Drawing2D.GraphicsPath();
            const int r = 8;
            path.AddArc(0, 0, r * 2, r * 2, 180, 90);
            path.AddArc(size - 1 - r * 2, 0, r * 2, r * 2, 270, 90);
            path.AddArc(size - 1 - r * 2, size - 1 - r * 2, r * 2, r * 2, 0, 90);
            path.AddArc(0, size - 1 - r * 2, r * 2, r * 2, 90, 90);
            path.CloseFigure();
            using var brush = new Drawing.SolidBrush(color);
            g.FillPath(brush, path);

            using var font = new Drawing.Font("Segoe UI", 18, Drawing.FontStyle.Bold, Drawing.GraphicsUnit.Pixel);
            using var format = new Drawing.StringFormat { Alignment = Drawing.StringAlignment.Center, LineAlignment = Drawing.StringAlignment.Center };
            g.DrawString("K", font, Drawing.Brushes.White, new Drawing.RectangleF(0, 1, size, size), format);
        }

        // GetHicon crea un icono de Windows (un recurso del sistema, no del GC): hay que destruirlo a mano.
        return Drawing.Icon.FromHandle(bitmap.GetHicon());
    }

    [LibraryImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool DestroyIcon(IntPtr handle);
}
