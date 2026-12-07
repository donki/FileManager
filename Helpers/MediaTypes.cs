using System.Globalization;
using FileManager.Models;

namespace FileManager.Helpers;

/// <summary>Que abre cada visor de la app: fotos, musica o videos.</summary>
public enum MediaKind
{
    /// <summary>Lo abre otra app (o no se puede abrir).</summary>
    None,
    Image,
    Audio,
    Video
}

/// <summary>
/// Que ficheros abren los visores de la app y con que lista se pasa de uno a otro: los del mismo tipo
/// de la carpeta, en el orden en que se ven en la lista.
/// </summary>
public static class MediaTypes
{
    // Lo que el control de imagen de Android decodifica (SVG, TIFF o ICO se abren con otra app).
    private static readonly HashSet<string> Images = new(StringComparer.OrdinalIgnoreCase)
        { "jpg", "jpeg", "png", "gif", "bmp", "webp", "heic", "heif" };

    // Lo que reproduce ExoPlayer (Media3) con los descodificadores del dispositivo.
    private static readonly HashSet<string> Audios = new(StringComparer.OrdinalIgnoreCase)
        { "mp3", "m4a", "aac", "ogg", "oga", "opus", "flac", "wav", "amr" };

    // Los contenedores que lee ExoPlayer (Media3); WMV, por ejemplo, se abre con otra app.
    private static readonly HashSet<string> Videos = new(StringComparer.OrdinalIgnoreCase)
        { "mp4", "m4v", "mkv", "webm", "3gp", "mov", "ts", "avi", "flv" };

    /// <summary>Con que visor de la app se abre este elemento (ninguno para carpetas y demas tipos).</summary>
    public static MediaKind KindOf(FileItem item)
    {
        if (item.IsDirectory)
            return MediaKind.None;
        var extension = item.Extension;
        if (Images.Contains(extension)) return MediaKind.Image;
        if (Audios.Contains(extension)) return MediaKind.Audio;
        if (Videos.Contains(extension)) return MediaKind.Video;
        return MediaKind.None;
    }

    /// <summary>
    /// Lista del visor: los elementos de <paramref name="items"/> del mismo tipo que
    /// <paramref name="current"/>, en su orden, y la posicion de este. Si no esta entre ellos (abierto
    /// desde los recientes con otra carpeta en pantalla), va el solo.
    /// </summary>
    public static (IReadOnlyList<FileItem> Items, int Index) Playlist(IEnumerable<FileItem> items, FileItem current)
    {
        var kind = KindOf(current);
        var list = items.Where(i => KindOf(i) == kind).ToList();
        var index = list.FindIndex(i => ReferenceEquals(i, current) || SamePath(i.FullPath, current.FullPath));
        if (index < 0)
            return (new[] { current }, 0);
        list[index] = current;
        return (list, index);
    }

    private static bool SamePath(string a, string b) => string.Equals(a, b, StringComparison.Ordinal);

    /// <summary>
    /// Nombre corto y conocido de un formato a partir de su tipo MIME de muestra (el de Media3 o el de
    /// MediaCodec): «video/av01» es «AV1». Si no se conoce, la parte de detras de la barra en mayusculas.
    /// </summary>
    public static string? CodecName(string? mime)
    {
        if (string.IsNullOrWhiteSpace(mime))
            return null;
        return mime.Trim().ToLowerInvariant() switch
        {
            "video/av01" => "AV1",
            "video/x-vnd.on2.vp9" => "VP9",
            "video/x-vnd.on2.vp8" => "VP8",
            "video/hevc" => "HEVC (H.265)",
            "video/avc" => "H.264",
            "video/dolby-vision" => "Dolby Vision",
            "video/mp4v-es" => "MPEG-4",
            "video/3gpp" => "H.263",
            "video/mpeg2" => "MPEG-2",
            "audio/opus" => "Opus",
            "audio/vorbis" => "Vorbis",
            "audio/mp4a-latm" => "AAC",
            "audio/ac3" => "AC-3",
            "audio/eac3" => "E-AC-3",
            "audio/eac3-joc" => "E-AC-3",
            "audio/ac4" => "AC-4",
            "audio/vnd.dts" => "DTS",
            "audio/flac" => "FLAC",
            "audio/mpeg" => "MP3",
            var other => other.Contains('/') ? other[(other.IndexOf('/') + 1)..].ToUpperInvariant() : other.ToUpperInvariant(),
        };
    }

    /// <summary>Tiempo de reproduccion: «m:ss», o «h:mm:ss» a partir de una hora.</summary>
    public static string FormatTime(TimeSpan time)
    {
        if (time < TimeSpan.Zero)
            time = TimeSpan.Zero;
        return time.TotalHours >= 1
            ? string.Format(CultureInfo.InvariantCulture, "{0}:{1:00}:{2:00}", (int)time.TotalHours, time.Minutes, time.Seconds)
            : string.Format(CultureInfo.InvariantCulture, "{0}:{1:00}", (int)time.TotalMinutes, time.Seconds);
    }
}
