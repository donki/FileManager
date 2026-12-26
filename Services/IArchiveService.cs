using FileManager.Models;

namespace FileManager.Services;

/// <summary>Formatos en los que se puede comprimir.</summary>
public enum ArchiveFormat
{
    Zip,
    TarGz,
    Tar
}

/// <summary>El comprimido lleva contraseña: hace falta, o la que se ha dado no vale.</summary>
public sealed class ArchivePasswordException(bool wrong, Exception? inner = null) : Exception("The archive needs a password.", inner)
{
    /// <summary>Se dio una contraseña y no es la buena (false = aun no se ha dado ninguna).</summary>
    public bool Wrong { get; } = wrong;
}

/// <summary>El fichero esta danado o no es un comprimido de los que se saben leer.</summary>
public sealed class ArchiveDamagedException(Exception? inner = null) : Exception("The archive is damaged or not supported.", inner);

/// <summary>Lo que ha dejado una descompresion.</summary>
/// <param name="Created">Rutas creadas: la carpeta nueva o, «aqui», cada elemento.</param>
/// <param name="Skipped">Entradas que no se han sacado (enlaces o rutas que se salian de la carpeta).</param>
public sealed record ExtractResult(IReadOnlyList<string> Created, IReadOnlyList<string> Skipped);

/// <summary>
/// Comprimir y descomprimir ficheros en formatos abiertos. Todo va fuera del hilo de la interfaz, con
/// progreso y cancelacion, y nunca deja nada a medias ni sustituye lo que ya habia.
/// </summary>
public interface IArchiveService
{
    /// <summary>¿Es un comprimido de los que se saben descomprimir? (por el nombre).</summary>
    bool CanExtract(string path);

    /// <summary>
    /// Descomprime junto al comprimido o en <paramref name="destination"/>. Con
    /// <paramref name="intoFolder"/>, en una carpeta nueva con el nombre del comprimido; si no, los
    /// elementos sueltos. Lo que ya existe se respeta: lo nuevo se llama «nombre (2)».
    /// </summary>
    /// <exception cref="ArchivePasswordException">Hace falta contraseña o no es la buena.</exception>
    /// <exception cref="ArchiveDamagedException">No se puede leer.</exception>
    Task<ExtractResult> ExtractAsync(string archive, string destination, bool intoFolder, string? password = null,
        CancellationToken cancellationToken = default, IProgress<TransferProgress>? progress = null);

    /// <summary>Comprime los ficheros y carpetas en <paramref name="target"/>, que no debe existir.</summary>
    Task CompressAsync(IReadOnlyList<string> paths, string target, ArchiveFormat format,
        CancellationToken cancellationToken = default, IProgress<TransferProgress>? progress = null);
}
