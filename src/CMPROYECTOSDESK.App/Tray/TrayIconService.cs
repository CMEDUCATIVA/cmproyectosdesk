using System.Drawing;
using System.Windows.Forms;
using Microsoft.Extensions.Logging;
using CMPROYECTOSDESK.App.Panel;

namespace CMPROYECTOSDESK.App.Tray;

/// <summary>
/// Icono en el área de notificación. Es la vía de acceso que siempre funciona: si el
/// atajo global lo tiene otra aplicación y el usuario ha desactivado la activación por
/// borde, CMPROYECTOSDESK sigue estando a un clic.
///
/// Se usa el <see cref="NotifyIcon"/> de WinForms porque es el propio icono de bandeja de
/// Windows, sin dependencias externas. Su menú es un menú nativo del sistema, que es
/// exactamente lo que se espera aquí; los menús contextuales del árbol, en cambio, son de
/// WPF y siguen los estilos Fluent.
/// </summary>
public sealed class TrayIconService : IDisposable
{
    private readonly PanelController _panel;
    private readonly ILogger<TrayIconService> _logger;

    private NotifyIcon? _notifyIcon;
    private ToolStripMenuItem? _pinItem;
    private bool _disposed;

    public TrayIconService(PanelController panel, ILogger<TrayIconService> logger)
    {
        _panel = panel;
        _logger = logger;
    }

    public void Initialize()
    {
        if (_notifyIcon is not null)
        {
            return;
        }

        var menu = new ContextMenuStrip();

        var showItem = new ToolStripMenuItem("Mostrar panel", null, (_, _) => _panel.Toggle())
        {
            Font = new Font(SystemFonts.MenuFont!, System.Drawing.FontStyle.Bold),
        };

        _pinItem = new ToolStripMenuItem("Fijar panel", null, (_, _) => _panel.TogglePin())
        {
            CheckOnClick = false,
            Checked = _panel.IsPinned,
        };

        menu.Items.Add(showItem);
        menu.Items.Add(_pinItem);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(new ToolStripMenuItem($"Salir de {AppInfo.DisplayName}", null, (_, _) =>
            System.Windows.Application.Current.Shutdown()));

        // El estado de «Fijar» se refresca al abrir el menú, no se mantiene sincronizado:
        // el panel también se fija desde su propio botón y desde el atajo.
        menu.Opening += (_, _) => _pinItem.Checked = _panel.IsPinned;

        _notifyIcon = new NotifyIcon
        {
            Icon = LoadIcon(),
            Text = $"{AppInfo.DisplayName} — espacios de trabajo",
            Visible = true,
            ContextMenuStrip = menu,
        };

        _notifyIcon.MouseClick += OnMouseClick;
        _logger.LogInformation("Icono de bandeja activo.");
    }

    /// <summary>
    /// Aviso de arranque. CMPROYECTOSDESK nace invisible, así que sin esto no hay forma de
    /// distinguir «está en marcha esperando» de «no ha arrancado».
    /// </summary>
    public void ShowStartupHint()
    {
        if (_notifyIcon is null)
        {
            return;
        }

        _notifyIcon.ShowBalloonTip(
            8000,
            $"{AppInfo.DisplayName} está en marcha",
            $"Para abrir el panel, {_panel.ActivationSummary}.",
            ToolTipIcon.Info);
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        if (_notifyIcon is not null)
        {
            // Sin esto, el icono se queda «fantasma» en la bandeja hasta que el usuario
            // pasa el ratón por encima.
            _notifyIcon.Visible = false;
            _notifyIcon.MouseClick -= OnMouseClick;
            _notifyIcon.ContextMenuStrip?.Dispose();
            _notifyIcon.Icon?.Dispose();
            _notifyIcon.Dispose();
            _notifyIcon = null;
        }

        _disposed = true;
    }

    // El tipo va cualificado a propósito: los alias globales del proyecto apuntan al
    // MouseEventArgs de WPF, y aquí quien manda es el de WinForms.
    private void OnMouseClick(object? sender, System.Windows.Forms.MouseEventArgs e)
    {
        // El botón derecho ya lo gestiona el menú contextual.
        if (e.Button == MouseButtons.Left)
        {
            _panel.Toggle();
        }
    }

    private Icon LoadIcon()
    {
        try
        {
            var uri = new Uri("pack://application:,,,/Assets/cmproyectosdesk.ico", UriKind.Absolute);
            var resource = System.Windows.Application.GetResourceStream(uri);

            if (resource is not null)
            {
                using var stream = resource.Stream;

                // Se pide el tamaño que la bandeja usa realmente en este equipo, que
                // depende del escalado de pantalla.
                return new Icon(stream, SystemInformation.SmallIconSize);
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "No se pudo cargar el icono de CMPROYECTOSDESK; se usa el genérico.");
        }

        return SystemIcons.Application;
    }
}
