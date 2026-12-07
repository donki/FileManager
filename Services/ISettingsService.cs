using FileManager.Models;

namespace FileManager.Services;

/// <summary>
/// Preferencias ligeras del usuario, almacenadas en el dispositivo (constitucion 16).
/// </summary>
public interface ISettingsService
{
    /// <summary>Idioma elegido: "es", "en" o cadena vacia para seguir al sistema.</summary>
    string Language { get; set; }

    bool ShowHiddenFiles { get; set; }

    bool ConfirmDelete { get; set; }

    /// <summary>Fotos y videos con su miniatura en la lista en vez del icono (activado por defecto).</summary>
    bool ShowThumbnails { get; set; }

    /// <summary>Tamano de las miniaturas en la lista (mediano por defecto).</summary>
    ThumbnailSize ThumbnailSize { get; set; }

    /// <summary>Fotos, musica y videos se abren con los visores de la app (activado por defecto).</summary>
    bool OpenMediaInApp { get; set; }

    /// <summary>Al terminar una cancion el reproductor sigue con la siguiente de la carpeta (por defecto) o se para.</summary>
    bool ContinueAfterSong { get; set; }

    SortMode Sort { get; set; }
}
