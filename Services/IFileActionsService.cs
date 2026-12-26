namespace FileManager.Services;

/// <summary>Abrir y compartir ficheros con las aplicaciones del dispositivo.</summary>
public interface IFileActionsService
{
    /// <summary>Abre el fichero con la aplicacion asociada del sistema.</summary>
    /// <returns><c>false</c> si ninguna aplicacion puede abrir ese tipo de fichero.</returns>
    Task<bool> OpenAsync(string path);

    /// <summary>
    /// Abre el selector de compartir del sistema con uno o varios ficheros y carpetas
    /// (las carpetas se envian comprimidas en .zip). Con <paramref name="asZip"/>, todo junto en un
    /// solo .zip.
    /// </summary>
    Task ShareAsync(IReadOnlyList<string> paths, string title, bool asZip = false);
}
