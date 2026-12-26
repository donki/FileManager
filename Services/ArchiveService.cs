using System.Formats.Tar;
using System.IO.Compression;
using FileManager.Models;
using SharpCompress.Compressors.BZip2;
using SharpCompress.Compressors.Xz;
using SharpCompress.Readers;
using SevenZipArchive = SharpCompress.Archives.SevenZip.SevenZipArchive;
using SharpZipArchive = SharpCompress.Archives.Zip.ZipArchive;
using ZstdStream = SharpCompress.Compressors.ZStandard.DecompressionStream;

namespace FileManager.Services;

/// <inheritdoc cref="IArchiveService"/>
/// <remarks>
/// .NET pone el ZIP (al escribir), el TAR y el GZIP; SharpCompress (MIT), el ZIP al leer, el 7z y los
/// flujos bz2, xz y zst; SharpZipLib (MIT), los ZIP con contraseña: SharpCompress no abre los que
/// llevan el tamaño detras de los datos, que es como los escriben muchos programas.
/// </remarks>
public sealed class ArchiveService : IArchiveService
{
    /// <summary>Extensiones que se descomprimen, las compuestas primero: tambien son las que se quitan del nombre.</summary>
    private static readonly string[] Extensions =
    {
        ".tar.gz", ".tar.bz2", ".tar.xz", ".tar.zst",
        ".tgz", ".tbz2", ".tbz", ".txz", ".tzst",
        ".zip", ".7z", ".tar", ".gz", ".bz2", ".xz", ".zst"
    };

    public bool CanExtract(string path) => ExtensionOf(path) is not null;

    private static string? ExtensionOf(string path) =>
        Extensions.FirstOrDefault(e => Path.GetFileName(path) is { } n && n.Length > e.Length && n.EndsWith(e, StringComparison.OrdinalIgnoreCase));

    /// <summary>Nombre sin la extension de comprimido («fotos.tar.gz» → «fotos»).</summary>
    public static string BaseName(string path)
    {
        var name = Path.GetFileName(path);
        return ExtensionOf(path) is { } e ? name[..^e.Length] : Path.GetFileNameWithoutExtension(name);
    }

    public static string ExtensionFor(ArchiveFormat format) => format switch
    {
        ArchiveFormat.TarGz => ".tar.gz",
        ArchiveFormat.Tar => ".tar",
        _ => ".zip"
    };

    // ============ Descomprimir ============

    public Task<ExtractResult> ExtractAsync(string archive, string destination, bool intoFolder, string? password = null,
        CancellationToken cancellationToken = default, IProgress<TransferProgress>? progress = null) =>
        Task.Run(() =>
        {
            // Se saca todo a una carpeta provisional en el mismo sitio y solo al terminar bien se pone
            // con su nombre: si se cancela o falla, se borra y no queda nada a medias.
            var staging = Path.Combine(destination, $".extract-{Guid.NewGuid():N}");
            Directory.CreateDirectory(staging);
            try
            {
                var skipped = new List<string>();
                try
                {
                    ExtractTo(archive, staging, password, skipped, cancellationToken, progress);
                }
                catch (Exception ex) when (IsBadData(ex))
                {
                    // Con una contraseña equivocada lo descifrado es basura: el error es el de un fichero danado.
                    throw password is null ? new ArchiveDamagedException(ex) : new ArchivePasswordException(wrong: true, ex);
                }

                var created = new List<string>();
                if (intoFolder)
                {
                    var folder = FreePath(Path.Combine(destination, BaseName(archive)), isDirectory: true);
                    Directory.Move(staging, folder);
                    created.Add(folder);
                }
                else
                {
                    foreach (var item in Directory.EnumerateFileSystemEntries(staging).ToList())
                    {
                        var isDirectory = Directory.Exists(item);
                        var target = FreePath(Path.Combine(destination, Path.GetFileName(item)), isDirectory);
                        if (isDirectory)
                            Directory.Move(item, target);
                        else
                            File.Move(item, target);
                        created.Add(target);
                    }
                }

                return new ExtractResult(created, skipped);
            }
            finally
            {
                TryDelete(staging);
            }
        }, cancellationToken);

    /// <summary>¿El error viene de lo que hay dentro del fichero (y no del disco, los permisos o de cancelar)?</summary>
    private static bool IsBadData(Exception ex) =>
        ex is InvalidDataException or EndOfStreamException
        || (ex is not (OperationCanceledException or ArchivePasswordException or IOException or UnauthorizedAccessException));

    private static void ExtractTo(string archive, string folder, string? password, List<string> skipped,
        CancellationToken token, IProgress<TransferProgress>? progress)
    {
        var head = new byte[8];
        using (var file = OpenRead(archive))
            file.ReadAtLeast(head, head.Length, throwOnEndOfStream: false);

        // Manda el contenido y no la extension: hay .zip que son .7z y al reves.
        if (head.AsSpan().StartsWith("PK"u8))
            ExtractZip(archive, folder, password, skipped, token, progress);
        else if (head.AsSpan().StartsWith(new byte[] { 0x37, 0x7A, 0xBC, 0xAF, 0x27, 0x1C }))
            Extract7z(archive, folder, password, skipped, token, progress);
        else
            ExtractStream(archive, head, folder, skipped, token, progress);
    }

    private static void ExtractZip(string archive, string folder, string? password, List<string> skipped,
        CancellationToken token, IProgress<TransferProgress>? progress)
    {
        using var zip = SharpZipArchive.Open(archive, new ReaderOptions { Password = password });
        var entries = zip.Entries.ToList();
        if (entries.Any(e => e.IsEncrypted))
        {
            ExtractProtectedZip(archive, folder, password ?? throw new ArchivePasswordException(wrong: false), skipped, token, progress);
            return;
        }

        var transfer = new FileSystemService.Transfer(progress, entries.Sum(e => Math.Max(0, e.Size)), token);
        foreach (var entry in entries)
        {
            token.ThrowIfCancellationRequested();
            if (TargetFor(folder, entry.Key, entry.IsDirectory, skipped) is not { } target)
                continue;
            using var input = entry.OpenEntryStream();
            // En un ZIP el tamaño y el CRC van apuntados: si no cuadran, esta danado o la contraseña no es.
            var (size, crc) = Save(input, target, entry.LastModifiedTime, transfer);
            if (size != entry.Size || (entry.Crc != 0 && (uint)entry.Crc != crc))
                throw new InvalidDataException("An entry does not match its checksum.");
        }
    }

    private static void ExtractProtectedZip(string archive, string folder, string password, List<string> skipped,
        CancellationToken token, IProgress<TransferProgress>? progress)
    {
        using var zip = new ICSharpCode.SharpZipLib.Zip.ZipFile(archive) { Password = password };
        var entries = zip.Cast<ICSharpCode.SharpZipLib.Zip.ZipEntry>().ToList();
        var transfer = new FileSystemService.Transfer(progress, entries.Sum(e => Math.Max(0, e.Size)), token);
        foreach (var entry in entries)
        {
            token.ThrowIfCancellationRequested();
            if (TargetFor(folder, entry.Name, entry.IsDirectory, skipped) is not { } target)
                continue;
            using var input = zip.GetInputStream(entry);
            var (size, crc) = Save(input, target, entry.DateTime, transfer);
            // Con AES el CRC suele ir a cero: lo comprueba su propio codigo de autenticacion.
            if (size != entry.Size || (entry is { HasCrc: true, Crc: not 0 } && (uint)entry.Crc != crc))
                throw new InvalidDataException("An entry does not match its checksum.");
        }
    }

    private static void Extract7z(string archive, string folder, string? password, List<string> skipped,
        CancellationToken token, IProgress<TransferProgress>? progress)
    {
        SevenZipArchive sevenZip;
        List<SharpCompress.Archives.SevenZip.SevenZipArchiveEntry> entries;
        try
        {
            sevenZip = SevenZipArchive.Open(archive, new ReaderOptions { Password = password });
            entries = sevenZip.Entries.ToList();
        }
        catch (SharpCompress.Common.CryptographicException ex) when (password is null)
        {
            // Con los nombres cifrados no se puede leer ni la lista.
            throw new ArchivePasswordException(wrong: false, ex);
        }

        using (sevenZip)
        {
            if (password is null && entries.Any(e => e.IsEncrypted))
                throw new ArchivePasswordException(wrong: false);

            var transfer = new FileSystemService.Transfer(progress, entries.Sum(e => Math.Max(0, e.Size)), token);
            // En orden y de una pasada: en un 7z «solido» ir fichero a fichero lo descomprime todo cada vez.
            using var reader = sevenZip.ExtractAllEntries();
            while (reader.MoveToNextEntry())
            {
                token.ThrowIfCancellationRequested();
                var entry = reader.Entry;
                if (TargetFor(folder, entry.Key, entry.IsDirectory, skipped) is not { } target)
                    continue;
                using var input = reader.OpenEntryStream();
                var (size, crc) = Save(input, target, entry.LastModifiedTime, transfer);
                if (size != entry.Size || (entry.Crc != 0 && (uint)entry.Crc != crc))
                    throw new InvalidDataException("An entry does not match its checksum.");
            }
        }
    }

    /// <summary>TAR (comprimido o no) o un solo fichero comprimido (gz, bz2, xz, zst).</summary>
    private static void ExtractStream(string archive, byte[] head, string folder, List<string> skipped,
        CancellationToken token, IProgress<TransferProgress>? progress)
    {
        var unwrap = DecompressorFor(head);
        bool isTar;
        using (var file = OpenRead(archive))
        using (var probe = unwrap?.Invoke(file) ?? file)
        {
            var block = new byte[512];
            var read = probe.ReadAtLeast(block, block.Length, throwOnEndOfStream: false);
            isTar = read == block.Length && block.AsSpan(257, 5).SequenceEqual("ustar"u8);
        }
        // Los TAR muy antiguos no llevan la marca: ahi vale la extension.
        isTar |= ExtensionOf(archive) is ".tar" or ".tgz" or ".tbz" or ".tbz2" or ".txz" or ".tzst" or ".tar.gz" or ".tar.bz2" or ".tar.xz" or ".tar.zst";

        if (!isTar && unwrap is null)
            throw new InvalidDataException("Unknown format.");

        // Aqui no se sabe cuanto ocupa lo de dentro: el progreso es lo leido del comprimido.
        using var source = OpenRead(archive);
        var transfer = new FileSystemService.Transfer(progress, source.Length, token);
        using var input = unwrap?.Invoke(source) ?? source;
        long counted = 0;
        void Advance(string name)
        {
            var position = source.Position;
            transfer.Add(position - counted, name);
            counted = position;
        }

        if (!isTar)
        {
            var name = BaseName(archive);
            Save(input, Path.Combine(folder, name), File.GetLastWriteTime(archive), transfer, () => Advance(name));
            return;
        }

        using var tar = new TarReader(input);
        while (tar.GetNextEntry() is { } entry)
        {
            token.ThrowIfCancellationRequested();
            var isDirectory = entry.EntryType == TarEntryType.Directory;
            if (entry.EntryType is TarEntryType.GlobalExtendedAttributes)
                continue;
            if (!isDirectory && entry.EntryType is not (TarEntryType.RegularFile or TarEntryType.V7RegularFile or TarEntryType.ContiguousFile))
            {
                // Enlaces y dispositivos: en el almacenamiento del movil no existen.
                skipped.Add(entry.Name);
                continue;
            }
            if (TargetFor(folder, entry.Name, isDirectory, skipped) is not { } target)
                continue;
            var name = Path.GetFileName(target);
            Save(entry.DataStream ?? Stream.Null, target, entry.ModificationTime.LocalDateTime, transfer, () => Advance(name));
        }
    }

    /// <summary>Con que se descomprime segun los primeros bytes, o null si no va comprimido.</summary>
    private static Func<Stream, Stream>? DecompressorFor(byte[] head)
    {
        var start = head.AsSpan();
        if (start.StartsWith(new byte[] { 0x1F, 0x8B }))
            return file => new GZipStream(file, CompressionMode.Decompress);
        if (start.StartsWith("BZh"u8))
            return file => new BZip2Stream(file, SharpCompress.Compressors.CompressionMode.Decompress, true);
        if (start.StartsWith(new byte[] { 0xFD, 0x37, 0x7A, 0x58, 0x5A, 0x00 }))
            return file => new XZStream(file);
        if (start.StartsWith(new byte[] { 0x28, 0xB5, 0x2F, 0xFD }))
            return file => new ZstdStream(file);
        return null;
    }

    private static FileStream OpenRead(string path) =>
        new(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, 64 * 1024, FileOptions.SequentialScan);

    /// <summary>
    /// Donde va una entrada dentro de <paramref name="folder"/>, con su carpeta ya creada, o null si no
    /// hay nada que escribir (una carpeta, o una ruta que se sale con «..», que no se saca nunca).
    /// </summary>
    internal static string? TargetFor(string folder, string? key, bool isDirectory, List<string> skipped)
    {
        var parts = (key ?? string.Empty).Split('/', '\\').Where(p => p.Length > 0 && p != ".").Select(CleanName).ToArray();
        if (parts.Length == 0)
            return null;
        if (parts.Contains(".."))
        {
            skipped.Add(key!);
            return null;
        }

        var target = Path.Combine(parts.Prepend(folder).ToArray());
        Directory.CreateDirectory(isDirectory ? target : Path.GetDirectoryName(target)!);
        // Dos entradas con el mismo nombre (o que se distinguen solo por las mayusculas): las dos.
        return isDirectory ? null : FreePath(target, isDirectory: false);
    }

    /// <summary>Los caracteres que el almacenamiento de Android (y las tarjetas SD) no admiten, por «_».</summary>
    private static string CleanName(string name) =>
        string.Concat(name.Select(c => c < ' ' || ":*?\"<>|".Contains(c) ? '_' : c));

    private static (long Size, uint Crc) Save(Stream input, string target, DateTime? modified,
        FileSystemService.Transfer transfer, Action? advance = null)
    {
        var name = Path.GetFileName(target);
        transfer.Report(name);
        long size = 0;
        var crc = uint.MaxValue;
        using (var output = new FileStream(target, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1))
        {
            var buffer = new byte[256 * 1024];
            int read;
            while ((read = input.Read(buffer, 0, buffer.Length)) > 0)
            {
                transfer.Token.ThrowIfCancellationRequested();
                output.Write(buffer, 0, read);
                size += read;
                crc = Crc(crc, buffer.AsSpan(0, read));
                if (advance is null)
                    transfer.Add(read, name);
                else
                    advance();
            }
        }

        if (modified is { Year: > 1970 and < 2100 } date)
            File.SetLastWriteTime(target, date);
        return (size, ~crc);
    }

    private static readonly uint[] CrcTable = Enumerable.Range(0, 256).Select(i =>
    {
        var c = (uint)i;
        for (var bit = 0; bit < 8; bit++)
            c = (c & 1) != 0 ? 0xEDB88320u ^ (c >> 1) : c >> 1;
        return c;
    }).ToArray();

    private static uint Crc(uint crc, ReadOnlySpan<byte> data)
    {
        foreach (var b in data)
            crc = CrcTable[(byte)(crc ^ b)] ^ (crc >> 8);
        return crc;
    }

    // ============ Comprimir ============

    public Task CompressAsync(IReadOnlyList<string> paths, string target, ArchiveFormat format,
        CancellationToken cancellationToken = default, IProgress<TransferProgress>? progress = null) =>
        Task.Run(() => Compress(paths, target, format, cancellationToken, progress), cancellationToken);

    /// <summary>Lo mismo que <see cref="CompressAsync"/>, en el hilo desde el que se llama.</summary>
    internal static void Compress(IReadOnlyList<string> paths, string target, ArchiveFormat format,
        CancellationToken cancellationToken = default, IProgress<TransferProgress>? progress = null)
    {
        // Se escribe con otro nombre y se renombra al acabar: nunca queda un comprimido a medias.
        var part = Path.Combine(Path.GetDirectoryName(target)!, $".compress-{Guid.NewGuid():N}");
        try
        {
            var transfer = new FileSystemService.Transfer(progress, FileSystemService.MeasureBytes(paths, cancellationToken), cancellationToken);
            using (var output = new FileStream(part, FileMode.CreateNew, FileAccess.Write, FileShare.None, 64 * 1024))
            {
                if (format == ArchiveFormat.Zip)
                {
                    WriteZip(paths, output, transfer);
                }
                else if (format == ArchiveFormat.Tar)
                {
                    WriteTar(paths, output, transfer);
                }
                else
                {
                    using var gzip = new GZipStream(output, CompressionLevel.Optimal, leaveOpen: true);
                    WriteTar(paths, gzip, transfer);
                }
            }
            File.Move(part, target);
            transfer.Finish();
        }
        finally
        {
            TryDelete(part);
        }
    }

    private static void WriteZip(IReadOnlyList<string> paths, Stream output, FileSystemService.Transfer transfer)
    {
        using var zip = new ZipArchive(output, ZipArchiveMode.Create, leaveOpen: true);
        foreach (var (source, name, isDirectory) in Entries(paths, transfer.Token))
        {
            var entry = zip.CreateEntry(isDirectory ? name + "/" : name, CompressionLevel.Optimal);
            // Las fechas de un ZIP van de 1980 a 2107.
            var date = File.GetLastWriteTime(source);
            entry.LastWriteTime = date.Year is >= 1980 and <= 2107 ? date : new DateTime(1980, 1, 1);
            if (isDirectory)
                continue;
            using var input = OpenRead(source);
            using var destination = entry.Open();
            transfer.Report(Path.GetFileName(source));
            new CountingStream(input, transfer, Path.GetFileName(source)).CopyTo(destination, 256 * 1024);
        }
    }

    private static void WriteTar(IReadOnlyList<string> paths, Stream output, FileSystemService.Transfer transfer)
    {
        using var tar = new TarWriter(output, TarEntryFormat.Pax, leaveOpen: true);
        foreach (var (source, name, isDirectory) in Entries(paths, transfer.Token))
        {
            var entry = new PaxTarEntry(isDirectory ? TarEntryType.Directory : TarEntryType.RegularFile, isDirectory ? name + "/" : name)
            {
                ModificationTime = new DateTimeOffset(File.GetLastWriteTimeUtc(source))
            };
            if (isDirectory)
            {
                tar.WriteEntry(entry);
                continue;
            }
            using var input = OpenRead(source);
            transfer.Report(Path.GetFileName(source));
            entry.DataStream = new CountingStream(input, transfer, Path.GetFileName(source));
            tar.WriteEntry(entry);
        }
    }

    /// <summary>Todo lo que va dentro: cada fichero y cada carpeta (tambien las vacias) con su ruta relativa.</summary>
    private static IEnumerable<(string Source, string Name, bool IsDirectory)> Entries(IReadOnlyList<string> paths, CancellationToken token)
    {
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var options = new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = FileAttributes.ReparsePoint, IgnoreInaccessible = false };
        foreach (var path in paths.Select(Path.TrimEndingDirectorySeparator))
        {
            token.ThrowIfCancellationRequested();
            var isDirectory = Directory.Exists(path);
            if (!isDirectory && !File.Exists(path))
                throw new FileNotFoundException(Path.GetFileName(path), path);

            // De carpetas distintas pueden venir dos con el mismo nombre.
            var original = Path.GetFileName(path) is { Length: > 0 } n ? n : "files";
            var name = original;
            for (var i = 2; !used.Add(name); i++)
                name = isDirectory ? $"{original} ({i})" : $"{Path.GetFileNameWithoutExtension(original)} ({i}){Path.GetExtension(original)}";

            yield return (path, name, isDirectory);
            if (!isDirectory)
                continue;
            foreach (var info in new DirectoryInfo(path).EnumerateFileSystemInfos("*", options))
            {
                token.ThrowIfCancellationRequested();
                yield return (info.FullName, name + "/" + Path.GetRelativePath(path, info.FullName).Replace('\\', '/'), info is DirectoryInfo);
            }
        }
    }

    /// <summary>Lee contando los bytes para el progreso y mirando si se ha cancelado.</summary>
    private sealed class CountingStream(Stream inner, FileSystemService.Transfer transfer, string name) : Stream
    {
        public override bool CanRead => true;
        public override bool CanSeek => inner.CanSeek;   // el TAR necesita saber la longitud antes de escribir
        public override bool CanWrite => false;
        public override long Length => inner.Length;
        public override long Position { get => inner.Position; set => inner.Position = value; }

        public override int Read(byte[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));

        public override int Read(Span<byte> buffer)
        {
            transfer.Token.ThrowIfCancellationRequested();
            var read = inner.Read(buffer);
            transfer.Add(read, name);
            return read;
        }

        public override long Seek(long offset, SeekOrigin origin) => inner.Seek(offset, origin);
        public override void Flush() { }
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }

    // ============ Comun ============

    private static string FreePath(string target, bool isDirectory) =>
        File.Exists(target) || Directory.Exists(target) ? FileSystemService.GetUniquePath(target, isDirectory) : target;

    private static void TryDelete(string path)
    {
        try
        {
            if (Directory.Exists(path))
                Directory.Delete(path, recursive: true);
            else
                File.Delete(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Se queda el resto (oculto); no tapa el error de verdad.
        }
    }
}
