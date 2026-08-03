namespace CMPROYECTOSDESK.App.Views.DragDrop;

/// <summary>Dónde se soltará el elemento respecto al nodo que hay bajo el cursor (§8).</summary>
public enum DropPosition
{
    /// <summary>Se inserta justo encima, como hermano.</summary>
    Before,

    /// <summary>Pasa a ser hijo de la rama señalada.</summary>
    Into,

    /// <summary>Se inserta justo debajo, como hermano.</summary>
    After,
}
