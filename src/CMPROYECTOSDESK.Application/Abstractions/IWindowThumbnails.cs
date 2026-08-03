namespace CMPROYECTOSDESK.Application.Abstractions;

/// <summary>Tamaño real de la ventana que se va a miniaturizar, en píxeles.</summary>
public readonly record struct ThumbnailSize(int Width, int Height)
{
    public bool IsEmpty => Width <= 0 || Height <= 0;
}

/// <summary>
/// Una miniatura viva enganchada a una ventana propia.
///
/// Mientras viva este objeto, el compositor dibuja la ventana de origen dentro del
/// rectángulo indicado. Al soltarlo, deja de dibujarla. No hay fotogramas ni temporizadores
/// de por medio: es la misma vía que usa la barra de tareas de Windows.
/// </summary>
public interface IWindowThumbnail : IDisposable
{
    /// <summary>Tamaño de la ventana de origen, para respetar su proporción.</summary>
    ThumbnailSize SourceSize { get; }

    /// <summary>Coloca la miniatura en ese rectángulo de la ventana de destino.</summary>
    void Place(int left, int top, int right, int bottom);
}

/// <summary>
/// Engancha miniaturas en vivo de otras ventanas dentro de una ventana propia (§16).
/// </summary>
public interface IWindowThumbnails
{
    /// <summary>
    /// Prepara la miniatura de <paramref name="source"/> dentro de <paramref name="destination"/>.
    ///
    /// Devuelve <c>null</c> si el compositor no acepta el enganche —la ventana de origen ya
    /// no existe, o pertenece a un proceso que no lo permite—. Quien llama debe entonces no
    /// enseñar nada: una burbuja vacía es peor que ninguna burbuja.
    /// </summary>
    IWindowThumbnail? Attach(nint destination, nint source);
}
