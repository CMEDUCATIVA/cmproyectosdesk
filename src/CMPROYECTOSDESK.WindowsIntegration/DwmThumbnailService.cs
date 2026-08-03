using Microsoft.Extensions.Logging;
using CMPROYECTOSDESK.Application.Abstractions;
using CMPROYECTOSDESK.WindowsIntegration.Native;

namespace CMPROYECTOSDESK.WindowsIntegration;

/// <summary>
/// Miniaturas en vivo pedidas al compositor de Windows (§16).
///
/// Es la misma pieza que usa la barra de tareas para sus vistas previas. No captura nada ni
/// refresca nada: se le dice al compositor qué ventana dibujar y dónde, y a partir de ahí lo
/// hace él, en la tarjeta gráfica. Por eso una miniatura viva no cuesta prácticamente nada
/// aunque enseñe un vídeo a pantalla completa.
///
/// Medido en este equipo con Windows 10: sigue dibujando aunque la ventana de origen esté
/// **minimizada**, que era la duda que decidía si el panel podía enseñarlas o no.
/// </summary>
public sealed class DwmThumbnailService : IWindowThumbnails
{
    private readonly ILogger<DwmThumbnailService> _logger;

    public DwmThumbnailService(ILogger<DwmThumbnailService> logger)
    {
        _logger = logger;
    }

    public IWindowThumbnail? Attach(nint destination, nint source)
    {
        if (destination == 0 || source == 0)
        {
            return null;
        }

        var result = NativeMethods.DwmRegisterThumbnail(destination, source, out var thumbnail);

        if (result != 0 || thumbnail == 0)
        {
            _logger.LogDebug(
                "El compositor no aceptó la miniatura de {Source} (código {Code}).", source, result);

            return null;
        }

        NativeMethods.DwmQueryThumbnailSourceSize(thumbnail, out var size);

        return new DwmThumbnail(thumbnail, new ThumbnailSize(size.Width, size.Height));
    }

    /// <summary>
    /// El enganche vivo. Se suelta al desecharlo, y hay que desecharlo: una miniatura
    /// registrada y olvidada sigue dibujándose en una ventana que quizá ya no se ve.
    /// </summary>
    private sealed class DwmThumbnail : IWindowThumbnail
    {
        private nint _handle;

        public DwmThumbnail(nint handle, ThumbnailSize sourceSize)
        {
            _handle = handle;
            SourceSize = sourceSize;
        }

        public ThumbnailSize SourceSize { get; }

        public void Place(int left, int top, int right, int bottom)
        {
            if (_handle == 0)
            {
                return;
            }

            var properties = new DWM_THUMBNAIL_PROPERTIES
            {
                dwFlags = NativeMethods.DWM_TNP_RECTDESTINATION
                          | NativeMethods.DWM_TNP_OPACITY
                          | NativeMethods.DWM_TNP_VISIBLE
                          | NativeMethods.DWM_TNP_SOURCECLIENTAREAONLY,
                rcDestination = new RECT { Left = left, Top = top, Right = right, Bottom = bottom },
                opacity = 255,
                fVisible = true,

                // Solo el contenido de la ventana, sin su marco ni su barra de título: lo que
                // interesa reconocer es la página o el documento, no el borde del programa.
                fSourceClientAreaOnly = true,
            };

            NativeMethods.DwmUpdateThumbnailProperties(_handle, ref properties);
        }

        public void Dispose()
        {
            if (_handle == 0)
            {
                return;
            }

            NativeMethods.DwmUnregisterThumbnail(_handle);
            _handle = 0;
        }
    }
}
