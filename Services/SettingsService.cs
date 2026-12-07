using FileManager.Models;
using Microsoft.Extensions.Logging;

namespace FileManager.Services;

/// <inheritdoc cref="ISettingsService"/>
public class SettingsService : ISettingsService
{
    private const string LanguageKey = "language";
    private const string ShowHiddenKey = "show_hidden";
    private const string ConfirmDeleteKey = "confirm_delete";
    private const string SortKey = "sort_mode";
    private const string ShowThumbnailsKey = "show_thumbnails";
    private const string ThumbnailSizeKey = "thumbnail_size";
    private const string OpenMediaInAppKey = "open_media_in_app";
    private const string ContinueAfterSongKey = "continue_after_song";

    private readonly ILogger<SettingsService> _logger;

    public SettingsService(ILogger<SettingsService> logger) => _logger = logger;

    public string Language
    {
        get => Preferences.Get(LanguageKey, LocalizationService.SystemLanguage);
        set => Preferences.Set(LanguageKey, value ?? LocalizationService.SystemLanguage);
    }

    public bool ShowHiddenFiles
    {
        get => Preferences.Get(ShowHiddenKey, false);
        set => Preferences.Set(ShowHiddenKey, value);
    }

    public bool ConfirmDelete
    {
        get => Preferences.Get(ConfirmDeleteKey, true);
        set => Preferences.Set(ConfirmDeleteKey, value);
    }

    public bool ShowThumbnails
    {
        get => Preferences.Get(ShowThumbnailsKey, true);
        set => Preferences.Set(ShowThumbnailsKey, value);
    }

    public bool OpenMediaInApp
    {
        get => Preferences.Get(OpenMediaInAppKey, true);
        set => Preferences.Set(OpenMediaInAppKey, value);
    }

    public bool ContinueAfterSong
    {
        get => Preferences.Get(ContinueAfterSongKey, true);
        set => Preferences.Set(ContinueAfterSongKey, value);
    }

    public ThumbnailSize ThumbnailSize
    {
        get
        {
            var stored = Preferences.Get(ThumbnailSizeKey, (int)ThumbnailSize.Medium);
            if (!Enum.IsDefined(typeof(ThumbnailSize), stored))
            {
                _logger.LogWarning("Discarding unknown stored thumbnail size {Value}", stored);
                return ThumbnailSize.Medium;
            }

            return (ThumbnailSize)stored;
        }
        set => Preferences.Set(ThumbnailSizeKey, (int)value);
    }

    public SortMode Sort
    {
        get
        {
            var stored = Preferences.Get(SortKey, (int)SortMode.NameAscending);
            // Un valor fuera de rango (dato corrupto o de una version anterior) no debe
            // romper la app: se vuelve al orden por defecto (constitucion 16).
            if (!Enum.IsDefined(typeof(SortMode), stored))
            {
                _logger.LogWarning("Discarding unknown stored sort mode {Value}", stored);
                return SortMode.NameAscending;
            }

            return (SortMode)stored;
        }
        set => Preferences.Set(SortKey, (int)value);
    }
}
