using System.Windows.Threading;
using Microsoft.Extensions.Logging;
using CMPROYECTOSDESK.Application.Abstractions;
using CMPROYECTOSDESK.Application.Services;
using CMPROYECTOSDESK.Domain;

namespace CMPROYECTOSDESK.App.Services;

/// <summary>
/// El reloj del guardado automático: cada tantos minutos baja a disco lo que se haya
/// aprendido de los programas vinculados.
///
/// Es una red de seguridad, no el mecanismo principal. Lo aprendido se guarda en cuanto un
/// programa se cierra, que es cuando el dato pasa a ser irrecuperable; esto cubre lo que
/// aquello no puede cubrir: que CMPROYECTOSDESK no llegue a enterarse del cierre porque se colgó, se
/// fue la luz o alguien mató el proceso. Por eso el intervalo puede ser largo sin perder
/// nada: media hora protege igual que cinco minutos, y molesta menos al disco.
///
/// El intervalo lo elige el usuario en Ajustes. Cero apaga el reloj y deja solo el guardado
/// al cerrarse.
/// </summary>
public sealed class AutoSaveScheduler : IDisposable
{
    private readonly ResourceMemoryService _memory;
    private readonly ISettingsService _settings;
    private readonly ILogger<AutoSaveScheduler> _logger;
    private readonly DispatcherTimer _timer;

    private bool _saving;

    public AutoSaveScheduler(
        ResourceMemoryService memory,
        ISettingsService settings,
        ILogger<AutoSaveScheduler> logger)
    {
        _memory = memory;
        _settings = settings;
        _logger = logger;

        _timer = new DispatcherTimer(DispatcherPriority.Background);
        _timer.Tick += OnTick;

        // Cambiar el intervalo en Ajustes tiene que notarse sin reiniciar.
        _settings.SettingsChanged += OnSettingsChanged;
    }

    /// <summary>
    /// Arranca el reloj, o lo para si el usuario lo ha desactivado. Se puede llamar tantas
    /// veces como haga falta: al cambiar el ajuste se vuelve a llamar y el reloj se ajusta.
    /// </summary>
    public void Apply()
    {
        var minutes = _settings.Current.AutoSaveMinutes;

        _timer.Stop();

        if (minutes <= 0)
        {
            _logger.LogInformation("Guardado automático desactivado por el usuario.");
            return;
        }

        _timer.Interval = TimeSpan.FromMinutes(minutes);
        _timer.Start();

        _logger.LogInformation("Guardado automático cada {Minutes} minutos.", minutes);
    }

    /// <summary>
    /// Guarda ahora lo que haya pendiente. Se usa también al salir del programa: es la
    /// última oportunidad de no perder lo aprendido en el último rato.
    /// </summary>
    public async Task SaveNowAsync()
    {
        if (_saving)
        {
            return;
        }

        _saving = true;

        try
        {
            var saved = await _memory.FlushAsync().ConfigureAwait(true);

            if (saved > 0)
            {
                _logger.LogInformation("Guardado automático: {Count} recursos actualizados.", saved);
            }
        }
        catch (Exception ex)
        {
            // El guardado de fondo nunca puede tumbar la aplicación: si falla, lo pendiente
            // sigue pendiente y el siguiente intento lo recoge.
            _logger.LogWarning(ex, "El guardado automático no pudo completarse.");
        }
        finally
        {
            _saving = false;
        }
    }

    private async void OnTick(object? sender, EventArgs e) => await SaveNowAsync();

    private void OnSettingsChanged(object? sender, ApplicationSettings settings) =>
        _timer.Dispatcher.Invoke(Apply);

    public void Dispose()
    {
        _settings.SettingsChanged -= OnSettingsChanged;
        _timer.Stop();
        _timer.Tick -= OnTick;
    }
}
