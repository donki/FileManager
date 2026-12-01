namespace FileManager.Models;

/// <summary>Tamano de las miniaturas de fotos y videos en la lista (Configuracion › Visualizacion).</summary>
public enum ThumbnailSize
{
    /// <summary>44 dp: lo mismo que el icono de los demas ficheros.</summary>
    Small = 0,

    /// <summary>72 dp (por defecto).</summary>
    Medium = 1,

    /// <summary>110 dp: para quien ve mal de cerca; la fila crece y el nombre puede ir en dos lineas.</summary>
    Large = 2
}
