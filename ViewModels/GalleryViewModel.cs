using FileManager.Models;
using FileManager.Services;
using Microsoft.Extensions.Logging;

namespace FileManager.ViewModels;

/// <summary>
/// Logica de la galeria: las fotos de la carpeta en el orden de la lista, pasar a la siguiente o a la
/// anterior, compartir, borrar (siempre con confirmacion), informacion y abrir con otra app. La
/// ampliacion la lleva <see cref="Helpers.ZoomState"/>.
/// </summary>
public sealed class GalleryViewModel
{
    private readonly List<FileItem> _items;
    private readonly IFileSystemService _files;
    private readonly IFileActionsService _actions;
    private readonly ILocalizationService _l;
    private readonly IDialogService _dialogs;
    private readonly IToastService _toast;
    private readonly ILogger _logger;

    public GalleryViewModel(IReadOnlyList<FileItem> items, int index, IFileSystemService files, IFileActionsService actions,
        ILocalizationService localization, IDialogService dialogs, IToastService toast, ILogger logger)
    {
        if (items.Count == 0)
            throw new ArgumentException("Nothing to show.", nameof(items));
        _items = items.ToList();
        Index = Math.Clamp(index, 0, _items.Count - 1);
        _files = files;
        _actions = actions;
        _l = localization;
        _dialogs = dialogs;
        _toast = toast;
        _logger = logger;
    }

    /// <summary>Ha cambiado la foto (o el contador): la pagina la vuelve a pintar.</summary>
    public event EventHandler? Changed;

    /// <summary>No queda ninguna foto (se han borrado todas): la pagina se cierra.</summary>
    public event EventHandler? CloseRequested;

    public IReadOnlyList<FileItem> Items => _items;

    public int Index { get; private set; }

    public FileItem Current => _items[Index];

    public string Title => Current.Name;

    public string Counter => $"{Index + 1} / {_items.Count}";

    public bool HasPrevious => Index > 0;

    public bool HasNext => Index < _items.Count - 1;

    /// <summary>Algo se ha borrado: la lista de la pantalla principal debe recargarse.</summary>
    public bool Modified { get; private set; }

    /// <summary>Pasa a la siguiente (<paramref name="step"/> 1) o a la anterior (-1). False si no hay.</summary>
    public bool Move(int step)
    {
        var target = Index + Math.Sign(step);
        if (step == 0 || target < 0 || target >= _items.Count)
            return false;
        Index = target;
        Changed?.Invoke(this, EventArgs.Empty);
        return true;
    }

    public bool Next() => Move(1);

    public bool Previous() => Move(-1);

    public async Task ShareAsync()
    {
        try
        {
            await _actions.ShareAsync(new[] { Current.FullPath }, Current.Name);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Could not share");
            await _dialogs.AlertAsync(_l["Error"], string.Format(_l.CurrentCulture, _l["ErrorShare"], ex.Message), _l["Ok"]);
        }
    }

    public async Task OpenWithAsync()
    {
        try
        {
            if (!await _actions.OpenAsync(Current.FullPath))
                await _dialogs.AlertAsync(_l["Error"], _l["ErrorNoAppForFile"], _l["Ok"]);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Could not open the file with another app");
            await _dialogs.AlertAsync(_l["Error"], string.Format(_l.CurrentCulture, _l["ErrorOpenFile"], ex.Message), _l["Ok"]);
        }
    }

    public Task DetailsAsync() =>
        _dialogs.AlertAsync(_l["Details"], MainViewModel.DescribeDetails(Current, _l, _files), _l["Close"]);

    /// <summary>
    /// Borra la foto que se ve, siempre preguntando antes (en pantalla completa es facil tocar sin
    /// querer). Despues se ve la siguiente, o la anterior si era la ultima; sin ninguna, se cierra.
    /// </summary>
    public async Task DeleteAsync()
    {
        var item = Current;
        var message = string.Format(_l.CurrentCulture, _l["DeleteFileConfirm"], item.Name);
        if (!await _dialogs.AlertAsync(_l["DeleteTitle"], message, _l["Delete"], _l["Cancel"]))
            return;

        OperationResult result;
        try
        {
            result = await _files.DeleteAsync(new[] { item.FullPath });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Delete failed");
            await _dialogs.AlertAsync(_l["Error"], string.Format(_l.CurrentCulture, _l["ErrorDelete"], ex.Message), _l["Ok"]);
            return;
        }

        if (result.HasErrors)
        {
            await _dialogs.AlertAsync(_l["Error"], string.Format(_l.CurrentCulture, _l["ErrorDelete"], string.Join("\n", result.Errors)), _l["Ok"]);
            return;
        }

        Modified = true;
        _toast.Show(string.Format(_l.CurrentCulture, _l["Deleted"], 1));
        _items.RemoveAt(Index);
        if (_items.Count == 0)
        {
            CloseRequested?.Invoke(this, EventArgs.Empty);
            return;
        }

        Index = Math.Min(Index, _items.Count - 1);
        Changed?.Invoke(this, EventArgs.Empty);
    }
}
