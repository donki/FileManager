using FileManager.Models;
using Microsoft.Extensions.Logging;

namespace FileManager.Services;

/// <inheritdoc cref="IFileSystemService"/>
public class FileSystemService : IFileSystemService
{
    private static readonly char[] InvalidNameChars = { '\\', '/', ':', '*', '?', '"', '<', '>', '|' };

    private const int MaxSearchResults = 500;

    private readonly ILogger<FileSystemService> _logger;

    public FileSystemService(ILogger<FileSystemService> logger) => _logger = logger;

    public string RootPath
    {
        get
        {
#if ANDROID
            var external = Android.OS.Environment.ExternalStorageDirectory?.AbsolutePath;
            if (!string.IsNullOrEmpty(external) && Directory.Exists(external))
                return external;
#endif
            return "/storage/emulated/0";
        }
    }

    public IReadOnlyList<StorageVolume> GetVolumes()
    {
        Func<IEnumerable<string?>> appDirs = Array.Empty<string?>;
#if ANDROID
        appDirs = () => (Android.App.Application.Context.GetExternalFilesDirs(null) ?? Array.Empty<Java.IO.File>())
            .Select(d => d?.AbsolutePath);
#endif
        return BuildVolumes(RootPath, appDirs, Directory.Exists);
    }

    /// <summary>
    /// Memorias del dispositivo a partir de la carpeta privada de la app en cada una (lo que da
    /// <c>GetExternalFilesDirs</c>: <c>.../Android/data/&lt;paquete&gt;/files</c>): la raiz de cada
    /// memoria es lo que va antes de <c>/Android/</c>. La interna va siempre primera; se saltan las
    /// carpetas nulas o sin <c>/Android/</c>, las repetidas y las que no existen. Funciona desde la
    /// API 19 y no necesita reflexion sobre StorageVolume.
    /// </summary>
    internal IReadOnlyList<StorageVolume> BuildVolumes(string internalRoot, Func<IEnumerable<string?>> appDirs, Func<string, bool> exists)
    {
        var volumes = new List<StorageVolume> { new(internalRoot, IsRemovable: false) };
        try
        {
            foreach (var path in appDirs())
            {
                var cut = path?.IndexOf("/Android/", StringComparison.Ordinal) ?? -1;
                if (path is null || cut <= 0)
                    continue;

                var root = path[..cut];
                if (volumes.Any(v => string.Equals(v.RootPath, root, StringComparison.OrdinalIgnoreCase)) || !exists(root))
                    continue;

                volumes.Add(new StorageVolume(root, IsRemovable: true));
            }
        }
        catch (Exception ex)
        {
            // Sin la lista de memorias se sigue con la interna, que es lo que habia antes.
            _logger.LogWarning(ex, "Could not list the storage volumes");
        }
        return volumes;
    }

    public Task<IReadOnlyList<FileItem>> ListAsync(string path, bool showHidden, SortMode sort, CancellationToken cancellationToken = default) =>
        Task.Run<IReadOnlyList<FileItem>>(() =>
        {
            var directory = new DirectoryInfo(path);
            var items = new List<FileItem>();

            foreach (var entry in directory.EnumerateFileSystemInfos())
            {
                cancellationToken.ThrowIfCancellationRequested();

                var item = ToItem(entry);
                if (item is null || (item.IsHidden && !showHidden))
                    continue;

                // El recuento de cada carpeta tambien aqui, fuera del hilo de la interfaz.
                if (item.IsDirectory)
                    item.EntryCount = CountEntries(item.FullPath);
                items.Add(item);
            }

            return Sort(items, sort);
        }, cancellationToken);

    public Task<IReadOnlyList<FileItem>> SearchAsync(string path, string query, bool showHidden, CancellationToken cancellationToken = default) =>
        Task.Run<IReadOnlyList<FileItem>>(() =>
        {
            var results = new List<FileItem>();
            var pending = new Queue<string>();
            pending.Enqueue(path);

            // Recorrido en anchura propio: EnumerateFileSystemInfos con SearchOption.AllDirectories
            // aborta el recorrido entero en cuanto una subcarpeta no es accesible, y en Android
            // hay varias (por ejemplo /storage/emulated/0/Android/data).
            while (pending.Count > 0 && results.Count < MaxSearchResults)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var current = pending.Dequeue();

                IEnumerable<FileSystemInfo> entries;
                try
                {
                    entries = new DirectoryInfo(current).EnumerateFileSystemInfos().ToList();
                }
                catch (Exception ex) when (ex is UnauthorizedAccessException or IOException)
                {
                    _logger.LogDebug("Skipping unreadable folder {Path} during search: {Message}", current, ex.Message);
                    continue;
                }

                foreach (var entry in entries)
                {
                    var item = ToItem(entry);
                    if (item is null || (item.IsHidden && !showHidden))
                        continue;

                    if (item.Name.Contains(query, StringComparison.OrdinalIgnoreCase))
                    {
                        if (item.IsDirectory)
                            item.EntryCount = CountEntries(item.FullPath);
                        results.Add(item);
                        if (results.Count >= MaxSearchResults)
                        {
                            _logger.LogInformation("Search truncated at {Max} results", MaxSearchResults);
                            break;
                        }
                    }

                    if (item.IsDirectory)
                        pending.Enqueue(item.FullPath);
                }
            }

            return Sort(results, SortMode.NameAscending);
        }, cancellationToken);

    public Task<IReadOnlyList<FileItem>> RecentFilesAsync(string path, int count, bool showHidden, CancellationToken cancellationToken = default) =>
        Task.Run<IReadOnlyList<FileItem>>(() =>
        {
            // Monticulo de minimos con los «count» mas nuevos vistos: el de la cima es el primero que sale.
            var newest = new PriorityQueue<FileItem, DateTime>();
            var pending = new Queue<string>();
            pending.Enqueue(path);

            // Mismo recorrido en anchura que la busqueda, para saltar las carpetas ilegibles.
            while (pending.Count > 0 && count > 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var current = pending.Dequeue();

                IEnumerable<FileSystemInfo> entries;
                try
                {
                    entries = new DirectoryInfo(current).EnumerateFileSystemInfos().ToList();
                }
                catch (Exception ex) when (ex is UnauthorizedAccessException or IOException)
                {
                    _logger.LogDebug("Skipping unreadable folder {Path} for recent files: {Message}", current, ex.Message);
                    continue;
                }

                foreach (var entry in entries)
                {
                    var item = ToItem(entry);
                    if (item is null || (item.IsHidden && !showHidden))
                        continue;

                    if (item.IsDirectory)
                    {
                        pending.Enqueue(item.FullPath);
                    }
                    else if (newest.Count < count)
                    {
                        newest.Enqueue(item, item.Modified);
                    }
                    else if (newest.TryPeek(out _, out var oldest) && item.Modified > oldest)
                    {
                        newest.DequeueEnqueue(item, item.Modified);
                    }
                }
            }

            var result = new List<FileItem>(newest.Count);
            while (newest.TryDequeue(out var item, out _))
                result.Add(item);
            result.Reverse();
            return result;
        }, cancellationToken);

    public int CountEntries(string directoryPath)
    {
        try
        {
            return Directory.EnumerateFileSystemEntries(directoryPath).Count();
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException)
        {
            _logger.LogDebug("Cannot count entries of {Path}: {Message}", directoryPath, ex.Message);
            return -1;
        }
    }

    public NameValidation ValidateName(string? name, string parentPath, string? currentPath = null)
    {
        if (string.IsNullOrWhiteSpace(name))
            return NameValidation.Empty;

        name = name.Trim();

        if (name.IndexOfAny(InvalidNameChars) >= 0 || name is "." or "..")
            return NameValidation.InvalidCharacters;

        var target = Path.Combine(parentPath, name);

        // Renombrar un elemento con su propio nombre (o cambiando solo mayusculas) no es un conflicto.
        if (currentPath is not null && string.Equals(target, currentPath, StringComparison.OrdinalIgnoreCase))
            return NameValidation.Valid;

        if (File.Exists(target) || Directory.Exists(target))
            return NameValidation.AlreadyExists;

        return NameValidation.Valid;
    }

    public Task<string> CreateDirectoryAsync(string parentPath, string name) =>
        Task.Run(() =>
        {
            var target = Path.Combine(parentPath, name.Trim());
            Directory.CreateDirectory(target);
            _logger.LogInformation("Directory created");
            return target;
        });

    public Task<string> RenameAsync(string path, string newName) =>
        Task.Run(() =>
        {
            var parent = Path.GetDirectoryName(path)
                ?? throw new InvalidOperationException("The item has no parent folder.");
            var target = Path.Combine(parent, newName.Trim());

            if (Directory.Exists(path))
                Directory.Move(path, target);
            else
                File.Move(path, target);

            _logger.LogInformation("Item renamed");
            return target;
        });

    public Task<OperationResult> DeleteAsync(IReadOnlyList<string> paths, CancellationToken cancellationToken = default) =>
        Task.Run(() =>
        {
            var result = new OperationResult();

            foreach (var path in paths)
            {
                cancellationToken.ThrowIfCancellationRequested();

                try
                {
                    if (Directory.Exists(path))
                        Directory.Delete(path, recursive: true);
                    else if (File.Exists(path))
                        File.Delete(path);
                    else
                        continue;

                    result.Succeeded++;
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    // Un fallo en un elemento no aborta el lote, pero se informa (constitucion 17).
                    _logger.LogWarning(ex, "Delete failed for one item");
                    result.Errors.Add($"{Path.GetFileName(path)}: {ex.Message}");
                }
            }

            return result;
        }, cancellationToken);

    public IReadOnlyList<string> GetConflicts(IReadOnlyList<string> paths, string destination)
    {
        var conflicts = new List<string>();

        foreach (var path in paths)
        {
            var name = Path.GetFileName(path);
            var target = Path.Combine(destination, name);

            // Pegar en la carpeta de origen siempre genera copias con nombre nuevo,
            // no un conflicto que el usuario deba resolver.
            if (string.Equals(target, path, StringComparison.OrdinalIgnoreCase))
                continue;

            if (File.Exists(target) || Directory.Exists(target))
                conflicts.Add(name);
        }

        return conflicts;
    }

    public Task<OperationResult> PasteAsync(ClipboardEntry entry, string destination, ConflictResolution resolution,
        CancellationToken cancellationToken = default, IProgress<TransferProgress>? progress = null) =>
        Task.Run(() =>
        {
            var result = new OperationResult();
            // Lo que ocupa cada elemento, medido antes de empezar: da el total de la barra y lo que
            // avanza un elemento que se mueve de golpe (renombrar dentro de la misma memoria).
            var sizes = new Dictionary<string, long>(StringComparer.Ordinal);
            foreach (var path in entry.Paths)
                sizes[path] = MeasureBytes(new[] { path }, cancellationToken);
            var transfer = new Transfer(progress, sizes.Values.Sum(), cancellationToken);

            foreach (var source in entry.Paths)
            {
                cancellationToken.ThrowIfCancellationRequested();

                try
                {
                    var isDirectory = Directory.Exists(source);
                    if (!isDirectory && !File.Exists(source))
                    {
                        result.Errors.Add(Path.GetFileName(source));
                        continue;
                    }

                    if (isDirectory && IsInside(source, destination))
                        throw new InvalidOperationException("A folder cannot be pasted inside itself.");

                    var name = Path.GetFileName(source);
                    var target = Path.Combine(destination, name);
                    var samePlace = string.Equals(target, source, StringComparison.OrdinalIgnoreCase);

                    if (samePlace)
                    {
                        // Mover a la misma carpeta no hace nada; copiar genera "nombre (2)".
                        if (entry.IsMove)
                            continue;

                        target = GetUniquePath(target, isDirectory);
                    }
                    else if (File.Exists(target) || Directory.Exists(target))
                    {
                        if (resolution == ConflictResolution.KeepBoth)
                            target = GetUniquePath(target, isDirectory);
                        else if (IsInside(target, source))
                            // Reemplazar la carpeta que contiene lo que se pega (pegar p/x/x en p)
                            // borraria tambien el origen antes de moverlo o copiarlo.
                            throw new InvalidOperationException("An item cannot replace the folder that contains it.");
                        else
                            DeleteTarget(target);
                    }

                    if (isDirectory)
                        MoveOrCopyDirectory(source, target, entry.IsMove, transfer, sizes[source]);
                    else
                        MoveOrCopyFile(source, target, entry.IsMove, transfer, sizes[source]);

                    result.Succeeded++;
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
                {
                    _logger.LogWarning(ex, "Paste failed for one item");
                    result.Errors.Add($"{Path.GetFileName(source)}: {ex.Message}");
                }
            }

            transfer.Finish();
            return result;
        }, cancellationToken);

    public bool IsInside(string path, string destination)
    {
        var normalizedPath = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
        var normalizedDestination = Path.TrimEndingDirectorySeparator(Path.GetFullPath(destination));

        return normalizedDestination.StartsWith(normalizedPath + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)
            || string.Equals(normalizedDestination, normalizedPath, StringComparison.OrdinalIgnoreCase);
    }

    private static void DeleteTarget(string target)
    {
        if (Directory.Exists(target))
            Directory.Delete(target, recursive: true);
        else if (File.Exists(target))
            File.Delete(target);
    }

    /// <summary>
    /// ¿Estan las dos rutas en la misma memoria? En Android cada una cuelga de /storage: la interna en
    /// /storage/emulated/&lt;usuario&gt; y cada tarjeta en /storage/&lt;id&gt;. Fuera de /storage se da por
    /// buena (y si no lo es, renombrar falla y se copia).
    /// </summary>
    internal static bool SameVolume(string a, string b) =>
        string.Equals(VolumeKey(a), VolumeKey(b), StringComparison.OrdinalIgnoreCase);

    private static string VolumeKey(string path)
    {
        var parts = Path.GetFullPath(path).Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length >= 3 && parts[0] == "storage" && parts[1] == "emulated")
            return string.Join('/', parts.Take(3));
        if (parts.Length >= 2 && parts[0] == "storage")
            return string.Join('/', parts.Take(2));
        return "/";
    }

    /// <summary>Bytes de todo lo que se va a pegar (los ficheros de las carpetas incluidos).</summary>
    internal static long MeasureBytes(IEnumerable<string> paths, CancellationToken cancellationToken)
    {
        long total = 0;
        foreach (var path in paths)
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                if (File.Exists(path))
                {
                    total += new FileInfo(path).Length;
                }
                else if (Directory.Exists(path))
                {
                    var options = new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true, AttributesToSkip = 0 };
                    foreach (var file in new DirectoryInfo(path).EnumerateFiles("*", options))
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        total += file.Length;
                    }
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Sin medir un elemento la barra va algo a saltos, pero el pegado sigue.
            }
        }
        return total;
    }

    private static void MoveOrCopyFile(string source, string target, bool move, Transfer transfer, long size)
    {
        if (move)
        {
            // Entre memorias distintas (interna y tarjeta SD) mover es copiar y borrar. File.Move
            // tambien lo hace por dentro, pero de un tiron: sin progreso y sin poder cancelarlo.
            if (SameVolume(source, target))
            {
                try
                {
                    File.Move(source, target);
                    transfer.Skip(Path.GetFileName(source), size);
                    return;
                }
                catch (IOException) when (File.Exists(source) && !File.Exists(target))
                {
                    // El sistema no ha podido renombrar: se copia y se borra, como entre memorias.
                }
            }

            CopyFile(source, target, transfer);
            File.Delete(source);
            return;
        }

        CopyFile(source, target, transfer);
    }

    private static void MoveOrCopyDirectory(string source, string target, bool move, Transfer transfer, long size)
    {
        if (move)
        {
            if (SameVolume(source, target))
            {
                try
                {
                    Directory.Move(source, target);
                    transfer.Skip(Path.GetFileName(source), size);
                    return;
                }
                catch (IOException) when (Directory.Exists(source) && !Directory.Exists(target))
                {
                    // No se ha podido renombrar: se copia y se borra.
                }
            }

            CopyDirectory(source, target, transfer);
            Directory.Delete(source, recursive: true);
            return;
        }

        CopyDirectory(source, target, transfer);
    }

    private static void CopyDirectory(string source, string target, Transfer transfer)
    {
        Directory.CreateDirectory(target);

        foreach (var file in Directory.EnumerateFiles(source))
            CopyFile(file, Path.Combine(target, Path.GetFileName(file)), transfer);

        foreach (var directory in Directory.EnumerateDirectories(source))
        {
            transfer.Token.ThrowIfCancellationRequested();
            CopyDirectory(directory, Path.Combine(target, Path.GetFileName(directory)), transfer);
        }
    }

    /// <summary>
    /// Copia un fichero a trozos (en vez de <c>File.Copy</c>, que no avisa ni se puede parar),
    /// contando los bytes y mirando la cancelacion en cada trozo. Si se cancela o falla a medias, el
    /// fichero de destino incompleto se borra. Conserva la fecha de modificacion del original.
    /// </summary>
    internal static void CopyFile(string source, string target, Transfer transfer)
    {
        transfer.Token.ThrowIfCancellationRequested();
        var name = Path.GetFileName(source);
        transfer.Report(name);
        try
        {
            using (var input = new FileStream(source, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, 1, FileOptions.SequentialScan))
            using (var output = new FileStream(target, FileMode.Create, FileAccess.Write, FileShare.None, 1))
            {
                var buffer = new byte[Transfer.ChunkSize];
                int read;
                while ((read = input.Read(buffer, 0, buffer.Length)) > 0)
                {
                    transfer.Token.ThrowIfCancellationRequested();
                    output.Write(buffer, 0, read);
                    transfer.Add(read, name);
                }
            }
            File.SetLastWriteTimeUtc(target, File.GetLastWriteTimeUtc(source));
        }
        catch
        {
            try
            {
                File.Delete(target);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Se queda el resto; no tapa el error de verdad.
            }
            throw;
        }
    }

    /// <summary>Cuenta de bytes de un pegado y avisos de progreso (como mucho unos diez por segundo).</summary>
    internal sealed class Transfer(IProgress<TransferProgress>? progress, long total, CancellationToken token)
    {
        public const int ChunkSize = 1024 * 1024;

        private static readonly long ReportEvery = TimeSpan.FromMilliseconds(100).Ticks;

        private long _done;
        private long _lastReport = long.MinValue;

        public CancellationToken Token { get; } = token;

        public long Done => _done;

        /// <summary>Empieza un fichero: se avisa aunque no toque, para que se vea su nombre.</summary>
        public void Report(string name) => Send(name, force: true);

        public void Add(long bytes, string name)
        {
            _done += bytes;
            Send(name, force: false);
        }

        /// <summary>Un elemento movido de golpe (sin copiar bytes): cuenta entero.</summary>
        public void Skip(string name, long bytes)
        {
            _done += bytes;
            Send(name, force: true);
        }

        public void Finish() => progress?.Report(new TransferProgress(Math.Max(_done, total), Math.Max(_done, total), string.Empty));

        private void Send(string name, bool force)
        {
            if (progress is null)
                return;
            var now = DateTime.UtcNow.Ticks;
            if (!force && now - _lastReport < ReportEvery)
                return;
            _lastReport = now;
            progress.Report(new TransferProgress(_done, Math.Max(_done, total), name));
        }
    }

    /// <summary>
    /// Devuelve una ruta libre anadiendo " (2)", " (3)"… al nombre. En las carpetas el punto no
    /// separa ninguna extension: "release.v2" pasa a "release.v2 (2)", no a "release (2).v2".
    /// </summary>
    internal static string GetUniquePath(string target, bool isDirectory)
    {
        var directory = Path.GetDirectoryName(target) ?? string.Empty;
        var name = isDirectory ? Path.GetFileName(target) : Path.GetFileNameWithoutExtension(target);
        var extension = isDirectory ? string.Empty : Path.GetExtension(target);

        for (var index = 2; index < int.MaxValue; index++)
        {
            var candidate = Path.Combine(directory, $"{name} ({index}){extension}");
            if (!File.Exists(candidate) && !Directory.Exists(candidate))
                return candidate;
        }

        throw new IOException("No free name is available for this item.");
    }

    private FileItem? ToItem(FileSystemInfo entry)
    {
        try
        {
            var isDirectory = (entry.Attributes & FileAttributes.Directory) == FileAttributes.Directory;

            return new FileItem
            {
                Name = entry.Name,
                FullPath = entry.FullName,
                IsDirectory = isDirectory,
                Size = isDirectory ? 0 : ((FileInfo)entry).Length,
                Modified = entry.LastWriteTime,
                IsHidden = entry.Name.StartsWith('.')
            };
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Una entrada ilegible (enlace roto, permisos) no debe tumbar el listado completo.
            _logger.LogDebug("Skipping unreadable entry: {Message}", ex.Message);
            return null;
        }
    }

    private static IReadOnlyList<FileItem> Sort(List<FileItem> items, SortMode sort)
    {
        // Las carpetas siempre van antes que los ficheros, sea cual sea el criterio.
        IOrderedEnumerable<FileItem> ordered = items.OrderByDescending(i => i.IsDirectory);

        ordered = sort switch
        {
            SortMode.NameDescending => ordered.ThenByDescending(i => i.Name, StringComparer.CurrentCultureIgnoreCase),
            SortMode.DateDescending => ordered.ThenByDescending(i => i.Modified),
            SortMode.DateAscending => ordered.ThenBy(i => i.Modified),
            SortMode.SizeDescending => ordered.ThenByDescending(i => i.Size),
            SortMode.SizeAscending => ordered.ThenBy(i => i.Size),
            _ => ordered.ThenBy(i => i.Name, StringComparer.CurrentCultureIgnoreCase)
        };

        return ordered.ToList();
    }
}
