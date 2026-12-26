using System.Collections.ObjectModel;
using FileManager.Helpers;
using FileManager.Models;
using FileManager.Services;
using Microsoft.Extensions.Logging;

namespace FileManager.ViewModels;

/// <summary>Lo que la pantalla principal hace con sus propios controles y la logica no puede hacer.</summary>
public interface IMainView
{
    void FocusSearch();

    void UnfocusSearch();

    Task OpenSettingsAsync();

    Task OpenAboutAsync();

    /// <summary>Abre la galeria o un reproductor con <paramref name="items"/>, empezando por el de <paramref name="index"/>.</summary>
    Task OpenViewerAsync(MediaKind kind, IReadOnlyList<FileItem> items, int index);
}

/// <summary>Un tramo de la ruta de migas: su texto, la carpeta a la que lleva y si es la actual.</summary>
public sealed record Crumb(string Label, string Path, bool IsLast);

/// <summary>
/// Logica de la pantalla principal (explorador): carpeta actual, listado, filtro, busqueda, seleccion
/// multiple, portapapeles y menus. La pagina solo vuelca este estado en sus controles
/// (<see cref="Changed"/>) y le pasa los toques; asi todo esto se prueba sin interfaz (General 8.6).
/// </summary>
public class MainViewModel
{
    /// <summary>Control de la pagina (x:Name) y clave del texto fijo que lleva.</summary>
    public static readonly IReadOnlyDictionary<string, string> StaticTexts = new Dictionary<string, string>
    {
        ["FileSearchBar"] = "SearchPlaceholder",
        ["EmptyHintLabel"] = "EmptyFolderHint",
        ["PermissionTitleLabel"] = "PermissionTitle",
        ["PermissionBodyLabel"] = "PermissionBody",
        ["PermissionButton"] = "PermissionGrant",
        ["PasteConfirmButton"] = "Paste",
        ["PasteCancelButton"] = "Cancel",
        ["TransferCancelButton"] = "Cancel",
        ["SelectAllButton"] = "SelectAll",
        ["SelShareButton"] = "ShareSelected",
        ["RecentTitleLabel"] = "RecentFiles",
    };

    /// <summary>Cuantos ficheros recientes se ensenan en la franja de arriba.</summary>
    public const int RecentCount = 12;

    private readonly IFileSystemService _files;
    private readonly IFileClipboardService _clipboard;
    private readonly IFileActionsService _actions;
    private readonly IArchiveService _archives;
    private readonly ISettingsService _settings;
    private readonly ILocalizationService _l;
    private readonly IStoragePermissionService _permissions;
    private readonly IToastService _toast;
    private readonly IDialogService _dialogs;
    private readonly IMainView _view;
    private readonly ILogger _logger;

    /// <summary>Lista completa cargada de la carpeta (sin filtrar). <see cref="Items"/> es su vista filtrada.</summary>
    private readonly List<FileItem> _allItems = new();

    private CancellationTokenSource? _searchCts;

    private CancellationTokenSource? _recentCts;

    /// <summary>El pegado en curso (null si no hay ninguno).</summary>
    private CancellationTokenSource? _transferCts;

    /// <summary>Texto de lo que se esta haciendo: copiar, mover, comprimir o descomprimir {0}.</summary>
    private string _transferText = "TransferCopying";

    /// <summary>Memorias montadas (la interna, la primera); se repregunta en cada carga.</summary>
    private IReadOnlyList<StorageVolume> _volumes;

    public MainViewModel(
        IFileSystemService files,
        IFileClipboardService clipboard,
        IFileActionsService actions,
        IArchiveService archives,
        ISettingsService settings,
        ILocalizationService localization,
        IStoragePermissionService permissions,
        IToastService toast,
        IDialogService dialogs,
        IMainView view,
        ILogger logger)
    {
        _files = files;
        _clipboard = clipboard;
        _actions = actions;
        _archives = archives;
        _settings = settings;
        _l = localization;
        _permissions = permissions;
        _toast = toast;
        _dialogs = dialogs;
        _view = view;
        _logger = logger;

        CurrentPath = _files.RootPath;
        EmptyTitle = _l["EmptyFolder"];
        _volumes = _files.GetVolumes();
    }

    /// <summary>Algo del estado de la pantalla ha cambiado: la pagina lo vuelve a volcar.</summary>
    public event EventHandler? Changed;

    /// <summary>Elementos visibles (con el filtro por tipo aplicado), enlazados a la lista.</summary>
    public ObservableCollection<FileItem> Items { get; } = new();

    /// <summary>Ultimos ficheros modificados de todo el almacenamiento (franja de arriba en la raiz).</summary>
    public ObservableCollection<FileItem> RecentItems { get; } = new();

    /// <summary>La carga de los recientes en curso (o la ultima); las pruebas la esperan.</summary>
    public Task RecentTask { get; private set; } = Task.CompletedTask;

    // ---------- Estado ----------

    public string CurrentPath { get; private set; }

    /// <summary>Filtro por tipo activo (null = todos).</summary>
    public FileCategory? TypeFilter { get; private set; }

    /// <summary>Modo de seleccion multiple activo (operaciones en lote).</summary>
    public bool SelectMode { get; private set; }

    public bool SearchActive { get; private set; }

    /// <summary>Se pidio el permiso y estamos esperando a que el usuario vuelva de los ajustes.</summary>
    public bool AwaitingPermission { get; private set; }

    // ---------- Lo que se ve ----------

    public string Title { get; private set; } = string.Empty;

    public string Subtitle { get; private set; } = string.Empty;

    public bool UpVisible { get; private set; }

    /// <summary>Boton de memorias: solo si hay mas de una (tarjeta SD metida) y fuera de la seleccion.</summary>
    public bool StorageVisible => _volumes.Count > 1 && !SelectMode;

    public bool PermissionVisible { get; private set; }

    public bool FilesVisible { get; private set; } = true;

    public bool EmptyVisible { get; private set; }

    public string EmptyIcon { get; private set; } = "ic_folder_open.png";

    public string EmptyTitle { get; private set; }

    public bool EmptyHintVisible { get; private set; } = true;

    public bool NewFolderVisible { get; private set; } = true;

    public bool SearchButtonVisible { get; private set; } = true;

    public bool SearchBarVisible { get; private set; }

    /// <summary>Texto que debe tener el buscador; al salir de la busqueda se vacia.</summary>
    public string SearchText { get; private set; } = string.Empty;

    public bool SelectionBarVisible { get; private set; }

    public string SelectionCountText { get; private set; } = string.Empty;

    public bool PasteBarVisible { get; private set; }

    public string PasteText { get; private set; } = string.Empty;

    public bool IsBusy { get; private set; }

    /// <summary>Barra de progreso de un pegado (copiar o mover) en curso.</summary>
    public bool TransferVisible { get; private set; }

    /// <summary>De 0 a 1.</summary>
    public double TransferFraction { get; private set; }

    /// <summary>Que se copia y cuanto va (dos lineas).</summary>
    public string TransferText { get; private set; } = string.Empty;

    /// <summary>Hay un pegado en marcha: no se empieza otro hasta que acabe o se cancele.</summary>
    public bool Transferring => _transferCts is not null;

    /// <summary>Franja de ultimos ficheros: solo en la raiz, fuera de busqueda y seleccion y con algo que ensenar.</summary>
    public bool RecentVisible =>
        RecentItems.Count > 0 && FilesVisible && !PermissionVisible && !SearchActive && !SelectMode && IsInternalRoot(CurrentPath);

    /// <summary>Ruta de migas de la carpeta actual; cambia de objeto cuando hay que redibujarla.</summary>
    public IReadOnlyList<Crumb> Breadcrumb { get; private set; } = Array.Empty<Crumb>();

    private void Notify() => Changed?.Invoke(this, EventArgs.Empty);

    // ============ Ciclo de vida y permisos ============

    /// <summary>Al aparecer la pagina: textos, barra de pegar y estado del permiso.</summary>
    public async Task AppearingAsync()
    {
        UpdateHeader();
        UpdatePasteBar();
        await RefreshAccessAsync();
    }

    /// <summary>
    /// Consulta el estado del permiso y muestra la lista o la pantalla de permisos.
    /// Android no informa del resultado de la pantalla de ajustes, asi que hay que
    /// preguntar de nuevo cada vez que la aplicacion recupera el foco.
    /// </summary>
    public async Task RefreshAccessAsync()
    {
        if (!_permissions.HasFullAccess)
        {
            ShowPermissionGate();
            return;
        }

        if (AwaitingPermission)
        {
            AwaitingPermission = false;
            _toast.Show(_l["PermissionGranted"]);
        }

        PermissionVisible = false;
        Notify();

        // Recargar durante una busqueda borraria los resultados que el usuario esta viendo.
        if (!SearchActive)
            await LoadAsync(CurrentPath);
    }

    /// <summary>El idioma ha cambiado: textos y, si hay acceso, el listado (fechas y recuentos).</summary>
    public async Task LanguageChangedAsync()
    {
        EmptyTitle = _l["EmptyFolder"];
        UpdateHeader();
        if (_permissions.HasFullAccess)
            await LoadAsync(CurrentPath);
    }

    private void ShowPermissionGate()
    {
        PermissionVisible = true;
        FilesVisible = false;
        EmptyVisible = false;
        NewFolderVisible = false;
        PasteBarVisible = false;
        Notify();
    }

    public async Task RequestPermissionAsync()
    {
        try
        {
            AwaitingPermission = true;
            await _permissions.RequestFullAccessAsync();
        }
        catch (Exception ex)
        {
            AwaitingPermission = false;
            _logger.LogError(ex, "Could not open the storage permission settings");
            await _dialogs.AlertAsync(_l["Error"], ex.Message, _l["Ok"]);
        }
    }

    // ============ Listado ============

    public async Task LoadAsync(string path)
    {
        // La tarjeta SD se puede meter o sacar con la app abierta.
        _volumes = _files.GetVolumes();

        if (!Directory.Exists(path))
        {
            // La carpeta pudo borrarse desde otra app mientras estabamos dentro (o sacarse la tarjeta).
            _logger.LogInformation("Current folder no longer exists, falling back to the root");
            path = _files.RootPath;
        }

        CurrentPath = path;
        SetBusy(true);

        try
        {
            var items = await _files.ListAsync(path, _settings.ShowHiddenFiles, _settings.Sort);
            Populate(items, isSearch: false);

            // Sin esperar: recorrer todo el almacenamiento tarda y la carpeta ya se ve.
            if (IsInternalRoot(path))
                RecentTask = LoadRecentAsync();
        }
        catch (UnauthorizedAccessException)
        {
            await _dialogs.AlertAsync(_l["Error"], string.Format(_l.CurrentCulture, _l["ErrorAccessDenied"], path), _l["Ok"]);
            await NavigateUpAsync();
        }
        catch (IOException ex)
        {
            _logger.LogError(ex, "Could not list the folder");
            await _dialogs.AlertAsync(_l["Error"], string.Format(_l.CurrentCulture, _l["ErrorReadFolder"], ex.Message), _l["Ok"]);
        }
        finally
        {
            SetBusy(false);
        }
    }

    /// <summary>Recorre el almacenamiento y rellena <see cref="RecentItems"/>; la lista anterior se queda hasta que llega la nueva.</summary>
    private async Task LoadRecentAsync()
    {
        _recentCts?.Cancel();
        _recentCts = new CancellationTokenSource();
        var token = _recentCts.Token;

        try
        {
            var recent = await _files.RecentFilesAsync(_files.RootPath, RecentCount, _settings.ShowHiddenFiles, token);
            if (token.IsCancellationRequested)
                return;

            RecentItems.Clear();
            foreach (var item in recent)
            {
                item.Icon = FileIcons.For(item);
                item.Details = DescribeRecent(item);
                RecentItems.Add(item);
            }
            Notify();
        }
        catch (OperationCanceledException)
        {
            // Sustituida por una carga posterior.
        }
        catch (Exception ex)
        {
            // La franja es un extra: si falla, se queda como estaba y la carpeta sigue funcionando.
            _logger.LogError(ex, "Could not load the recent files");
        }
    }

    /// <summary>Texto bajo el nombre de un fichero reciente: la fecha y la carpeta en la que esta.</summary>
    public string DescribeRecent(FileItem item)
    {
        var folder = Path.GetDirectoryName(item.FullPath) ?? string.Empty;
        var place = IsRoot(folder) ? VolumeLabel(VolumeOf(folder)) : Path.GetFileName(folder);
        // En dos lineas: con la letra grande, en una sola la carpeta no llegaba a verse.
        return $"{item.Modified.ToString("d MMM HH:mm", _l.CurrentCulture)}\n{place}";
    }

    /// <summary>Toque en un reciente: lo abre.</summary>
    public Task RecentTappedAsync(FileItem item) => OpenFileAsync(item);

    /// <summary>Pulsacion larga en un reciente: va a la carpeta que lo contiene.</summary>
    public async Task RecentLongPressedAsync(FileItem item)
    {
        var folder = Path.GetDirectoryName(item.FullPath);
        if (!string.IsNullOrEmpty(folder))
            await LoadAsync(folder);
    }

    private void Populate(IReadOnlyList<FileItem> items, bool isSearch)
    {
        // Cambiar de carpeta/lista sale del modo seleccion.
        if (SelectMode)
            ExitSelectionMode();

        _allItems.Clear();
        foreach (var item in items)
        {
            item.Icon = FileIcons.For(item);
            item.Details = DescribeItem(item);
            item.IsSelected = false;
            _allItems.Add(item);
        }

        FilesVisible = true;
        PermissionVisible = false;
        NewFolderVisible = !isSearch;

        ApplyFilter();

        EmptyIcon = isSearch ? "ic_search_empty.png" : "ic_folder_open.png";
        EmptyTitle = isSearch ? _l["NoSearchResults"] : _l["EmptyFolder"];
        EmptyHintVisible = !isSearch;

        BuildBreadcrumb();
        UpdateHeader();
        UpdatePasteBar();
    }

    /// <summary>Rellena <see cref="Items"/> desde la lista completa aplicando el filtro por tipo.
    /// Las CARPETAS se muestran siempre (para poder seguir navegando aunque haya filtro).</summary>
    private void ApplyFilter()
    {
        Items.Clear();
        foreach (var item in _allItems)
        {
            if (TypeFilter is null || item.IsDirectory || item.Category == TypeFilter)
                Items.Add(item);
        }
        EmptyVisible = Items.Count == 0;
    }

    /// <summary>Nombre localizado de una categoria de tipo (para el menu y el subtitulo).</summary>
    public string FilterName(FileCategory? category) => category switch
    {
        null => _l["FilterAll"],
        FileCategory.Image => _l["FilterImages"],
        FileCategory.Video => _l["FilterVideo"],
        FileCategory.Audio => _l["FilterAudio"],
        FileCategory.Document => _l["FilterDocuments"],
        FileCategory.Apk => _l["FilterApk"],
        FileCategory.Archive => _l["FilterArchives"],
        _ => _l["FilterOther"]
    };

    public async Task ShowFilterMenuAsync()
    {
        FileCategory?[] categories =
        {
            null, FileCategory.Image, FileCategory.Video, FileCategory.Audio,
            FileCategory.Document, FileCategory.Apk, FileCategory.Archive, FileCategory.Other
        };
        var options = categories.Select(c => (Label: FilterName(c), Cat: c)).ToArray();

        var choice = await _dialogs.ActionSheetAsync(_l["Filter"], _l["Cancel"], options.Select(o => o.Label).ToArray());
        if (choice is null || choice == _l["Cancel"])
            return;

        TypeFilter = options.FirstOrDefault(o => o.Label == choice).Cat;
        ApplyFilter();
        UpdateHeader();
    }

    /// <summary>Linea secundaria de cada fila: fecha y, para ficheros, tamano; para carpetas, su contenido.</summary>
    public string DescribeItem(FileItem item)
    {
        var culture = _l.CurrentCulture;
        var date = item.Modified.ToString("d MMM yyyy HH:mm", culture);

        if (!item.IsDirectory)
            return $"{date}  ·  {SizeFormatter.Format(item.Size, culture)}";

        // Ya contado al listar (en segundo plano); solo se lee aqui si llega sin contar.
        var count = item.EntryCount ?? _files.CountEntries(item.FullPath);
        var contents = count switch
        {
            < 0 => string.Empty,
            0 => _l["FolderEmpty"],
            1 => _l["FolderOneItem"],
            _ => string.Format(culture, _l["FolderItems"], count)
        };

        return string.IsNullOrEmpty(contents) ? date : $"{date}  ·  {contents}";
    }

    private void SetBusy(bool busy)
    {
        IsBusy = busy;
        Notify();
    }

    private void UpdateHeader()
    {
        var isRoot = IsRoot(CurrentPath);
        Title = isRoot ? VolumeLabel(VolumeOf(CurrentPath)) : Path.GetFileName(CurrentPath);
        UpVisible = !isRoot;

        var count = Items.Count switch
        {
            0 => string.Empty,
            1 => _l["OneItem"],
            _ => string.Format(_l.CurrentCulture, _l["ItemsCount"], Items.Count)
        };
        // Si hay filtro por tipo activo, se indica en el subtitulo.
        Subtitle = TypeFilter is null
            ? count
            : (string.IsNullOrEmpty(count) ? FilterName(TypeFilter) : $"{count}  ·  {FilterName(TypeFilter)}");
        Notify();
    }

    // ============ Navegacion ============

    private static bool SamePath(string a, string b) =>
        string.Equals(Path.TrimEndingDirectorySeparator(a), Path.TrimEndingDirectorySeparator(b), StringComparison.OrdinalIgnoreCase);

    /// <summary>Raiz de una memoria (la interna o una tarjeta SD).</summary>
    public bool IsRoot(string path) => _volumes.Any(v => SamePath(path, v.RootPath));

    private bool IsInternalRoot(string path) => SamePath(path, _files.RootPath);

    /// <summary>Memoria en la que esta una ruta; si no esta en ninguna conocida, la interna.</summary>
    private StorageVolume VolumeOf(string path)
    {
        var trimmed = Path.TrimEndingDirectorySeparator(path);
        return _volumes
            .Where(v =>
            {
                var root = Path.TrimEndingDirectorySeparator(v.RootPath);
                return SamePath(trimmed, root) || trimmed.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
            })
            .OrderByDescending(v => v.RootPath.Length)
            .FirstOrDefault() ?? _volumes[0];
    }

    /// <summary>Nombre de una memoria: «Almacenamiento interno», «Tarjeta SD» y, si hay varias, numeradas.</summary>
    public string VolumeLabel(StorageVolume volume)
    {
        if (!volume.IsRemovable)
            return _l["InternalStorage"];

        var removable = _volumes.Where(v => v.IsRemovable).ToList();
        var index = removable.FindIndex(v => SamePath(v.RootPath, volume.RootPath));
        return removable.Count > 1 && index >= 0 ? $"{_l["SdCard"]} {index + 1}" : _l["SdCard"];
    }

    /// <summary>Boton de memorias: elegir entre la interna y las tarjetas SD y saltar a su raiz.</summary>
    public async Task ShowStorageMenuAsync()
    {
        _volumes = _files.GetVolumes();
        var options = _volumes.Select(v => (Label: VolumeLabel(v), v.RootPath)).ToArray();

        var choice = await _dialogs.ActionSheetAsync(_l["Storage"], _l["Cancel"], options.Select(o => o.Label).ToArray());
        var target = options.FirstOrDefault(o => o.Label == choice);
        if (target.RootPath is null)
            return;

        if (SearchActive)
            ExitSearch();
        await LoadAsync(target.RootPath);
    }

    private void BuildBreadcrumb()
    {
        var volume = VolumeOf(CurrentPath);
        var root = Path.TrimEndingDirectorySeparator(volume.RootPath);
        var segments = new List<(string Label, string Path)> { (VolumeLabel(volume), root) };

        if (!IsRoot(CurrentPath) && CurrentPath.StartsWith(root, StringComparison.OrdinalIgnoreCase))
        {
            var relative = CurrentPath[root.Length..].Trim(Path.DirectorySeparatorChar);
            var accumulated = root;

            foreach (var segment in relative.Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries))
            {
                accumulated = Path.Combine(accumulated, segment);
                segments.Add((segment, accumulated));
            }
        }

        Breadcrumb = segments.Select((s, i) => new Crumb(s.Label, s.Path, i == segments.Count - 1)).ToList();
    }

    public async Task<bool> NavigateUpAsync()
    {
        if (SearchActive)
        {
            ExitSearch();
            await LoadAsync(CurrentPath);
            return true;
        }

        if (IsRoot(CurrentPath))
            return false;

        var parent = Path.GetDirectoryName(CurrentPath);
        if (string.IsNullOrEmpty(parent))
            return false;

        await LoadAsync(parent);
        return true;
    }

    /// <summary>
    /// Boton atras: en seleccion sale de la seleccion; en una busqueda o en una subcarpeta sube.
    /// Devuelve lo que hay que hacer, o null si la pagina no lo atiende (en la raiz).
    /// </summary>
    public Func<Task>? BackAction()
    {
        if (SelectMode)
            return () => { ExitSelectionMode(); return Task.CompletedTask; };

        // El boton atras de Android sube una carpeta en lugar de cerrar la aplicacion.
        if (SearchActive || !IsRoot(CurrentPath))
            return NavigateUpAsync;

        // En la raiz de la tarjeta SD, atras vuelve a la memoria interna antes de salir.
        if (!IsInternalRoot(CurrentPath))
            return () => LoadAsync(_files.RootPath);

        return null;
    }

    /// <summary>Pulsacion larga: inicia el modo seleccion y marca el elemento.</summary>
    public void ItemLongPressed(FileItem item)
    {
        if (!SelectMode)
            EnterSelectionMode();

        item.IsSelected = true;
        UpdateSelectionCount();
    }

    public async Task ItemTappedAsync(FileItem item)
    {
        // En modo seleccion, tocar una fila la marca/desmarca (no abre).
        if (SelectMode)
        {
            item.IsSelected = !item.IsSelected;
            UpdateSelectionCount();
            return;
        }

        if (item.IsDirectory)
        {
            if (SearchActive)
                ExitSearch();

            await LoadAsync(item.FullPath);
            return;
        }

        await OpenFileAsync(item);
    }

    /// <summary>
    /// Abre un fichero: fotos, musica y videos con los visores de la app (si el ajuste lo deja), con
    /// los del mismo tipo de la carpeta en el orden de la lista; lo demas, con otra app.
    /// </summary>
    private async Task OpenFileAsync(FileItem item)
    {
        var kind = MediaTypes.KindOf(item);
        if (_settings.OpenMediaInApp && kind != MediaKind.None)
        {
            var (items, index) = MediaTypes.Playlist(await SiblingsAsync(item), item);
            await _view.OpenViewerAsync(kind, items, index);
            return;
        }

        // Tocar un comprimido lo descomprime; para verlo con otra app esta «Abrir con».
        if (_archives.CanExtract(item.FullPath))
        {
            await ExtractAsync(item);
            return;
        }

        await OpenWithAsync(item);
    }

    /// <summary>
    /// La carpeta del fichero tal como se ve: la lista en pantalla si es la suya (con su orden y su
    /// filtro); si no (un reciente o un resultado de busqueda), se lee la carpeta con el orden elegido.
    /// </summary>
    private async Task<IReadOnlyList<FileItem>> SiblingsAsync(FileItem item)
    {
        var folder = Path.GetDirectoryName(item.FullPath);
        if (!SearchActive && folder is not null && SamePath(folder, CurrentPath) && Items.Contains(item))
            return Items.ToList();
        if (folder is null)
            return new[] { item };
        try
        {
            return await _files.ListAsync(folder, _settings.ShowHiddenFiles, _settings.Sort);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Could not list the folder of {Path}", item.FullPath);
            return new[] { item };
        }
    }

    /// <summary>Abre el fichero con otra app del dispositivo.</summary>
    private async Task OpenWithAsync(FileItem item)
    {
        try
        {
            if (!await _actions.OpenAsync(item.FullPath))
                await _dialogs.AlertAsync(_l["Error"], _l["ErrorNoAppForFile"], _l["Ok"]);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Could not open the file");
            await _dialogs.AlertAsync(_l["Error"], string.Format(_l.CurrentCulture, _l["ErrorOpenFile"], ex.Message), _l["Ok"]);
        }
    }

    // ============ Busqueda ============

    public async Task ToggleSearchAsync()
    {
        if (SearchActive)
        {
            ExitSearch();
            await LoadAsync(CurrentPath);
            return;
        }

        SearchActive = true;
        SearchBarVisible = true;
        Notify();
        _view.FocusSearch();
    }

    private void ExitSearch()
    {
        _searchCts?.Cancel();
        SearchActive = false;
        SearchBarVisible = false;
        SearchText = string.Empty;
        Notify();
        _view.UnfocusSearch();
    }

    /// <summary>Texto del buscador cambiado: espera breve y busca desde la carpeta actual.</summary>
    public async Task SearchTextChangedAsync(string? text, int debounceMs = 350)
    {
        SearchText = text ?? string.Empty;
        var query = SearchText.Trim();

        _searchCts?.Cancel();
        _searchCts = new CancellationTokenSource();
        var token = _searchCts.Token;

        if (query.Length == 0)
        {
            await LoadAsync(CurrentPath);
            return;
        }

        try
        {
            // Espera breve: no se lanza una busqueda por cada tecla pulsada.
            await Task.Delay(debounceMs, token);

            SetBusy(true);
            var results = await _files.SearchAsync(CurrentPath, query, _settings.ShowHiddenFiles, token);

            if (!token.IsCancellationRequested)
                Populate(results, isSearch: true);
        }
        catch (OperationCanceledException)
        {
            // Cancelada por una pulsacion posterior: no hay nada que informar.
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Search failed");
            await _dialogs.AlertAsync(_l["Error"], string.Format(_l.CurrentCulture, _l["ErrorSearch"], ex.Message), _l["Ok"]);
        }
        finally
        {
            if (!token.IsCancellationRequested)
                SetBusy(false);
        }
    }

    // ============ Menu de un elemento ============

    public async Task ItemMenuAsync(FileItem item)
    {
        // Las carpetas tambien se comparten: van comprimidas en un .zip.
        // «Abrir con» (otra app) solo en las fotos, musica y videos, que «Abrir» lleva al visor de la app.
        var options = new List<string> { _l["Select"], _l["Open"] };
        var isArchive = !item.IsDirectory && _archives.CanExtract(item.FullPath);
        if (isArchive)
        {
            options.Remove(_l["Open"]);
            options.AddRange(new[] { _l["Extract"], _l["OpenWith"] });
        }
        else if (_settings.OpenMediaInApp && MediaTypes.KindOf(item) != MediaKind.None)
        {
            options.Add(_l["OpenWith"]);
        }
        options.AddRange(new[] { _l["Share"], _l["Copy"], _l["Cut"] });
        if (!isArchive)
            options.Add(_l["Compress"]);
        options.AddRange(new[] { _l["Rename"], _l["Details"], _l["Delete"] });

        var choice = await _dialogs.ActionSheetAsync(item.Name, _l["Cancel"], options.ToArray());

        if (choice == _l["Select"])
        {
            EnterSelectionMode();
            item.IsSelected = true;
            UpdateSelectionCount();
        }
        else if (choice == _l["Open"])
        {
            if (item.IsDirectory)
                await LoadAsync(item.FullPath);
            else
                await OpenFileAsync(item);
        }
        else if (choice == _l["OpenWith"])
        {
            await OpenWithAsync(item);
        }
        else if (choice == _l["Extract"])
        {
            await ExtractAsync(item);
        }
        else if (choice == _l["Compress"])
        {
            await CompressAsync(new[] { item });
        }
        else if (choice == _l["Share"])
        {
            await ShareAsync(new[] { item });
        }
        else if (choice == _l["Copy"])
        {
            _clipboard.Set(new[] { item.FullPath }, isMove: false);
            _toast.Show(string.Format(_l.CurrentCulture, _l["Copied"], 1));
        }
        else if (choice == _l["Cut"])
        {
            _clipboard.Set(new[] { item.FullPath }, isMove: true);
            _toast.Show(string.Format(_l.CurrentCulture, _l["CutToClipboard"], 1));
        }
        else if (choice == _l["Rename"])
        {
            await RenameAsync(item);
        }
        else if (choice == _l["Details"])
        {
            await ShowDetailsAsync(item);
        }
        else if (choice == _l["Delete"])
        {
            await DeleteAsync(item);
        }
    }

    /// <summary>
    /// Comparte uno o varios elementos, tal cual (cada carpeta en su .zip) o todo en un solo .zip. Solo
    /// se pregunta si hay diferencia: una carpeta sola va siempre en .zip y un comprimido, tal cual.
    /// </summary>
    private async Task<bool> ShareAsync(IReadOnlyList<FileItem> items)
    {
        var asZip = false;
        if (items.Count > 1 || (!items[0].IsDirectory && items[0].Category != FileCategory.Archive))
        {
            var how = await _dialogs.ActionSheetAsync(_l["Share"], _l["Cancel"], _l["ShareAsIs"], _l["ShareAsZip"]);
            asZip = how == _l["ShareAsZip"];
            if (!asZip && how != _l["ShareAsIs"])
                return false;
        }

        var title = items.Count == 1
            ? items[0].Name
            : string.Format(_l.CurrentCulture, _l["ShareCount"], items.Count);

        // Comprimir una carpeta grande tarda: se ensena el indicador de actividad.
        var zipping = asZip || items.Any(i => i.IsDirectory);
        if (zipping)
            SetBusy(true);
        try
        {
            await _actions.ShareAsync(items.Select(i => i.FullPath).ToArray(), title, asZip);
            return true;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Could not share");
            await _dialogs.AlertAsync(_l["Error"], string.Format(_l.CurrentCulture, _l["ErrorShare"], ex.Message), _l["Ok"]);
            return false;
        }
        finally
        {
            if (zipping)
                SetBusy(false);
        }
    }

    /// <summary>Boton de compartir de la barra de seleccion: comparte todo lo marcado.</summary>
    public async Task ShareSelectedAsync()
    {
        var selected = SelectedItems();
        if (selected.Count == 0)
        {
            _toast.Show(_l["NothingSelected"]);
            return;
        }

        if (await ShareAsync(selected))
            ExitSelectionMode();
    }

    private async Task RenameAsync(FileItem item)
    {
        var name = await _dialogs.PromptAsync(_l["RenameTitle"], _l["RenamePrompt"], _l["Save"], _l["Cancel"], item.Name);
        if (name is null)
            return;

        var parent = Path.GetDirectoryName(item.FullPath) ?? CurrentPath;
        if (!await ValidateNameAsync(name, parent, item.FullPath))
            return;

        if (string.Equals(name.Trim(), item.Name, StringComparison.Ordinal))
            return;

        try
        {
            await _files.RenameAsync(item.FullPath, name);
            await LoadAsync(CurrentPath);
            _toast.Show(_l["Renamed"]);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Rename failed");
            await _dialogs.AlertAsync(_l["Error"], string.Format(_l.CurrentCulture, _l["ErrorRename"], ex.Message), _l["Ok"]);
        }
    }

    /// <summary>Texto de la ficha de detalles de un elemento.</summary>
    public string DescribeDetails(FileItem item) => DescribeDetails(item, _l, _files);

    /// <summary>Texto de la ficha de detalles (tambien la usa el boton de informacion de la galeria).</summary>
    public static string DescribeDetails(FileItem item, ILocalizationService l, IFileSystemService files)
    {
        var culture = l.CurrentCulture;
        var lines = new List<string>
        {
            $"{l["DetailsName"]}: {item.Name}",
            $"{l["DetailsPath"]}: {item.FullPath}",
            $"{l["DetailsType"]}: {(item.IsDirectory ? l["TypeFolder"] : DescribeFileType(item, l))}",
            $"{l["DetailsModified"]}: {item.Modified.ToString("F", culture)}"
        };

        if (item.IsDirectory)
        {
            var count = files.CountEntries(item.FullPath);
            if (count >= 0)
                lines.Add($"{l["DetailsContents"]}: {string.Format(culture, l["FolderItems"], count)}");
        }
        else
        {
            lines.Add($"{l["DetailsSize"]}: {SizeFormatter.Format(item.Size, culture)}");
        }

        return string.Join("\n\n", lines);
    }

    private Task ShowDetailsAsync(FileItem item) =>
        _dialogs.AlertAsync(_l["Details"], DescribeDetails(item), _l["Close"]);

    private static string DescribeFileType(FileItem item, ILocalizationService l) =>
        string.IsNullOrEmpty(item.Extension)
            ? l["TypeFile"]
            : $"{item.Extension.ToUpperInvariant()} · {MimeTypes.ForPath(item.FullPath)}";

    private async Task DeleteAsync(FileItem item)
    {
        if (_settings.ConfirmDelete)
        {
            var message = string.Format(
                _l.CurrentCulture,
                item.IsDirectory ? _l["DeleteFolderConfirm"] : _l["DeleteFileConfirm"],
                item.Name);

            if (!await _dialogs.AlertAsync(_l["DeleteTitle"], message, _l["Delete"], _l["Cancel"]))
                return;
        }

        await DeletePathsAsync(new[] { item.FullPath }, exitSelection: false);
    }

    private async Task DeletePathsAsync(IReadOnlyList<string> paths, bool exitSelection)
    {
        SetBusy(true);
        try
        {
            var result = await _files.DeleteAsync(paths);
            if (exitSelection)
                ExitSelectionMode();
            await LoadAsync(CurrentPath);

            if (result.HasErrors)
                await _dialogs.AlertAsync(_l["Error"], string.Format(_l.CurrentCulture, _l["ErrorDelete"], string.Join("\n", result.Errors)), _l["Ok"]);
            else
                _toast.Show(string.Format(_l.CurrentCulture, _l["Deleted"], result.Succeeded));
        }
        finally
        {
            SetBusy(false);
        }
    }

    // ============ Seleccion multiple / operaciones en lote ============

    public void EnterSelectionMode()
    {
        if (SelectMode)
            return;
        if (SearchActive)
            ExitSearch();
        SelectMode = true;
        SelectionBarVisible = true;
        SearchButtonVisible = false;
        NewFolderVisible = false;
        PasteBarVisible = false;
        UpdateSelectionCount();
    }

    public void ExitSelectionMode()
    {
        SelectMode = false;
        foreach (var it in _allItems)
            it.IsSelected = false;
        SelectionBarVisible = false;
        SearchButtonVisible = true;
        NewFolderVisible = !SearchActive;
        UpdatePasteBar();
    }

    public List<FileItem> SelectedItems() => Items.Where(i => i.IsSelected).ToList();

    private void UpdateSelectionCount()
    {
        var n = Items.Count(i => i.IsSelected);
        SelectionCountText = string.Format(_l.CurrentCulture, _l["SelectedCount"], n);
        Notify();
    }

    /// <summary>Marca todos los visibles o, si ya lo estaban, los desmarca.</summary>
    public void SelectAll()
    {
        var visible = Items.ToList();
        var allSelected = visible.Count > 0 && visible.All(i => i.IsSelected);
        foreach (var it in visible)
            it.IsSelected = !allSelected;
        UpdateSelectionCount();
    }

    public async Task BatchActionsAsync()
    {
        var selected = SelectedItems();
        if (selected.Count == 0)
        {
            _toast.Show(_l["NothingSelected"]);
            return;
        }

        var choice = await _dialogs.ActionSheetAsync(
            string.Format(_l.CurrentCulture, _l["SelectedCount"], selected.Count),
            _l["Cancel"],
            _l["Share"], _l["Copy"], _l["Cut"], _l["Compress"], _l["Delete"]);

        if (choice == _l["Share"])
        {
            if (await ShareAsync(selected))
                ExitSelectionMode();
        }
        else if (choice == _l["Copy"] || choice == _l["Cut"])
        {
            _clipboard.Set(selected.Select(i => i.FullPath).ToArray(), isMove: choice == _l["Cut"]);
            ExitSelectionMode();
        }
        else if (choice == _l["Compress"])
        {
            if (await CompressAsync(selected) && SelectMode)
                ExitSelectionMode();
        }
        else if (choice == _l["Delete"])
        {
            if (_settings.ConfirmDelete)
            {
                var message = string.Format(_l.CurrentCulture, _l["DeleteManyConfirm"], selected.Count);
                if (!await _dialogs.AlertAsync(_l["DeleteTitle"], message, _l["Delete"], _l["Cancel"]))
                    return;
            }

            await DeletePathsAsync(selected.Select(i => i.FullPath).ToArray(), exitSelection: true);
        }
    }

    // ============ Nueva carpeta ============

    public async Task NewFolderAsync()
    {
        var name = await _dialogs.PromptAsync(_l["NewFolderTitle"], _l["NewFolderPrompt"], _l["Save"], _l["Cancel"]);
        if (name is null)
            return;

        if (!await ValidateNameAsync(name, CurrentPath))
            return;

        try
        {
            await _files.CreateDirectoryAsync(CurrentPath, name);
            await LoadAsync(CurrentPath);
            _toast.Show(_l["FolderCreated"]);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Could not create the folder");
            await _dialogs.AlertAsync(_l["Error"], string.Format(_l.CurrentCulture, _l["ErrorCreateFolder"], ex.Message), _l["Ok"]);
        }
    }

    private async Task<bool> ValidateNameAsync(string name, string parent, string? currentPath = null)
    {
        var validation = _files.ValidateName(name, parent, currentPath);
        if (validation == NameValidation.Valid)
            return true;

        var message = validation switch
        {
            NameValidation.Empty => _l["ErrorNameEmpty"],
            NameValidation.InvalidCharacters => _l["ErrorNameInvalid"],
            _ => _l["ErrorNameExists"]
        };

        await _dialogs.AlertAsync(_l["Error"], message, _l["Ok"]);
        return false;
    }

    // ============ Portapapeles ============

    /// <summary>Barra de pegar: visible con algo copiado, fuera de la busqueda y con permiso.</summary>
    public void UpdatePasteBar()
    {
        var entry = _clipboard.Current;
        PasteBarVisible = _clipboard.HasContent && !SearchActive && _permissions.HasFullAccess && !Transferring;

        if (PasteBarVisible && entry is not null)
        {
            var action = entry.IsMove ? _l["Cut"] : _l["Copy"];
            var names = string.Join(", ", entry.Paths.Select(Path.GetFileName));
            PasteText = $"{action}: {names}";
        }
        Notify();
    }

    public void CancelPaste() => _clipboard.Clear();

    public async Task PasteAsync()
    {
        var entry = _clipboard.Current;
        if (entry is null || Transferring)
            return;

        // Pegar una carpeta dentro de si misma crearia una recursion infinita.
        if (entry.Paths.Any(p => Directory.Exists(p) && _files.IsInside(p, CurrentPath)))
        {
            await _dialogs.AlertAsync(_l["Error"], _l["ErrorPasteIntoItself"], _l["Ok"]);
            return;
        }

        var resolution = ConflictResolution.KeepBoth;
        var conflicts = _files.GetConflicts(entry.Paths, CurrentPath);

        if (conflicts.Count > 0)
        {
            var answer = await _dialogs.ActionSheetAsync(
                string.Format(_l.CurrentCulture, _l["OverwriteConfirm"], string.Join(", ", conflicts)),
                _l["Cancel"],
                _l["Replace"], _l["KeepBoth"]);

            if (answer == _l["Replace"])
                resolution = ConflictResolution.Replace;
            else if (answer != _l["KeepBoth"])
                return;
        }

        // La copia va en segundo plano con su barra de progreso y su boton de cancelar: con un video
        // de varios GB no hay que esperar a ciegas ni bloquear nada.
        var cts = new CancellationTokenSource();
        _transferCts = cts;
        _transferText = entry.IsMove ? "TransferMoving" : "TransferCopying";
        TransferVisible = true;
        TransferFraction = 0;
        TransferText = string.Format(_l.CurrentCulture, _l[_transferText], string.Empty).Trim();
        PasteBarVisible = false;
        Notify();
        var progress = new UiProgress(SynchronizationContext.Current, ShowTransfer);
        try
        {
            var result = await _files.PasteAsync(entry, CurrentPath, resolution, cts.Token, progress);

            // Tras mover, el portapapeles ya no apunta a rutas validas.
            if (entry.IsMove)
                _clipboard.Clear();

            EndTransfer();
            await LoadAsync(CurrentPath);

            if (result.HasErrors)
                await _dialogs.AlertAsync(_l["Error"], string.Format(_l.CurrentCulture, _l["ErrorPaste"], string.Join("\n", result.Errors)), _l["Ok"]);
            else
                _toast.Show(string.Format(_l.CurrentCulture, entry.IsMove ? _l["Moved"] : _l["Pasted"], result.Succeeded));
        }
        catch (OperationCanceledException)
        {
            // Lo terminado se queda; lo que estaba a medias ya se ha borrado. Al mover, el
            // portapapeles se queda con lo que falta por mover.
            if (entry.IsMove)
            {
                var left = entry.Paths.Where(p => File.Exists(p) || Directory.Exists(p)).ToArray();
                if (left.Length == 0)
                    _clipboard.Clear();
                else
                    _clipboard.Set(left, isMove: true);
            }

            EndTransfer();
            await LoadAsync(CurrentPath);
            _toast.Show(_l["TransferCancelled"]);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Paste failed");
            EndTransfer();
            await LoadAsync(CurrentPath);
            await _dialogs.AlertAsync(_l["Error"], string.Format(_l.CurrentCulture, _l["ErrorPaste"], ex.Message), _l["Ok"]);
        }
        finally
        {
            cts.Dispose();
        }
    }

    /// <summary>Boton de cancelar de la barra de progreso.</summary>
    public void CancelTransfer()
    {
        if (_transferCts is null || _transferCts.IsCancellationRequested)
            return;
        _transferCts.Cancel();
        TransferText = _l["TransferCancelling"];
        Notify();
    }

    /// <summary>Pinta por donde va la copia (llega en el hilo de la interfaz, por <see cref="Progress{T}"/>).</summary>
    public void ShowTransfer(TransferProgress progress)
    {
        // Un aviso rezagado despues de terminar (o ya cancelando) no toca la barra.
        if (_transferCts is null || _transferCts.IsCancellationRequested)
            return;
        var culture = _l.CurrentCulture;
        TransferFraction = progress.Fraction;
        var action = string.Format(culture, _l[_transferText], progress.CurrentName).Trim();
        var amount = string.Format(culture, _l["TransferAmount"],
            SizeFormatter.Format(progress.BytesDone, culture), SizeFormatter.Format(progress.BytesTotal, culture),
            (int)Math.Round(progress.Fraction * 100));
        TransferText = $"{action}\n{amount}";
        Notify();
    }

    /// <summary>
    /// Lleva los avisos de la copia al hilo de la interfaz (el contexto de sincronizacion desde el que
    /// se pego). A diferencia de <see cref="Progress{T}"/>, sin ese contexto (el banco de pruebas) no los
    /// manda a otro hilo, donde pintarian la pantalla a la vez que el de la interfaz: los descarta.
    /// </summary>
    internal sealed class UiProgress(SynchronizationContext? context, Action<TransferProgress> show) : IProgress<TransferProgress>
    {
        public void Report(TransferProgress value) => context?.Post(_ => show(value), null);
    }

    // ============ Comprimir y descomprimir ============

    /// <summary>Pregunta donde, pide la contraseña si hace falta y descomprime con progreso.</summary>
    private async Task ExtractAsync(FileItem item)
    {
        if (Transferring)
        {
            _toast.Show(_l["Working"]);
            return;
        }

        var toFolder = string.Format(_l.CurrentCulture, _l["ExtractToFolder"], ArchiveService.BaseName(item.FullPath));
        var where = await _dialogs.ActionSheetAsync(string.Format(_l.CurrentCulture, "{0}: {1}", _l["Extract"], item.Name),
            _l["Cancel"], toFolder, _l["ExtractHere"], _l["OpenWith"]);
        if (where == _l["OpenWith"])
        {
            await OpenWithAsync(item);
            return;
        }
        if (where != toFolder && where != _l["ExtractHere"])
            return;

        var destination = Path.GetDirectoryName(item.FullPath) ?? CurrentPath;
        string? password = null;
        while (true)
        {
            try
            {
                ExtractResult? result = null;
                if (!await RunArchiveAsync("Extracting", "ErrorExtract", async (token, progress) =>
                        result = await _archives.ExtractAsync(item.FullPath, destination, where == toFolder, password, token, progress)))
                    return;

                if (result!.Skipped.Count > 0)
                    await _dialogs.AlertAsync(_l["Extract"], string.Format(_l.CurrentCulture, _l["ExtractedSkipped"], result.Skipped.Count), _l["Ok"]);
                else
                    _toast.Show(string.Format(_l.CurrentCulture, _l["Extracted"], string.Join(", ", result.Created.Select(Path.GetFileName).Take(3))));
                return;
            }
            catch (ArchivePasswordException ex)
            {
                password = await _dialogs.PromptAsync(_l["ArchivePasswordTitle"], _l[ex.Wrong ? "ArchivePasswordWrong" : "ArchivePasswordPrompt"],
                    _l["Ok"], _l["Cancel"], isPassword: true);
                if (string.IsNullOrEmpty(password))
                    return;
            }
        }
    }

    /// <summary>Pregunta el formato y el nombre y comprime con progreso. True si se ha creado.</summary>
    private async Task<bool> CompressAsync(IReadOnlyList<FileItem> items)
    {
        if (Transferring)
        {
            _toast.Show(_l["Working"]);
            return false;
        }

        var formats = new Dictionary<string, ArchiveFormat>
        {
            [_l["CompressZip"]] = ArchiveFormat.Zip,
            [_l["CompressTarGz"]] = ArchiveFormat.TarGz,
            [_l["CompressTar"]] = ArchiveFormat.Tar
        };
        var choice = await _dialogs.ActionSheetAsync(_l["Compress"], _l["Cancel"], formats.Keys.ToArray());
        if (choice is null || !formats.TryGetValue(choice, out var format))
            return false;

        var folder = Path.GetDirectoryName(items[0].FullPath) ?? CurrentPath;
        var extension = ArchiveService.ExtensionFor(format);
        var suggested = items.Count > 1 ? (IsRoot(folder) ? VolumeLabel(VolumeOf(folder)) : Path.GetFileName(folder))
            : items[0].IsDirectory ? items[0].Name
            : Path.GetFileNameWithoutExtension(items[0].Name);
        var name = await _dialogs.PromptAsync(_l["Compress"], string.Format(_l.CurrentCulture, _l["CompressNamePrompt"], extension),
            _l["Compress"], _l["Cancel"], suggested);
        if (name is null)
            return false;

        // El usuario puede escribir la extension o no; un nombre vacio se avisa, no se vuelve «.zip».
        name = name.Trim();
        if (name.Length > 0 && !name.EndsWith(extension, StringComparison.OrdinalIgnoreCase))
            name += extension;
        if (!await ValidateNameAsync(name, folder))
            return false;

        var paths = items.Select(i => i.FullPath).ToArray();
        if (!await RunArchiveAsync("Compressing", "ErrorCompress", (token, progress) =>
                _archives.CompressAsync(paths, Path.Combine(folder, name), format, token, progress)))
            return false;
        _toast.Show(string.Format(_l.CurrentCulture, _l["Compressed"], name));
        return true;
    }

    /// <summary>
    /// Hace el trabajo con la barra de progreso y su boton de cancelar y recarga la carpeta. True si ha
    /// terminado; si se cancela o falla, lo dice y devuelve false. Lo de la contraseña lo trata quien llama.
    /// </summary>
    private async Task<bool> RunArchiveAsync(string text, string error, Func<CancellationToken, IProgress<TransferProgress>, Task> work)
    {
        using var cts = new CancellationTokenSource();
        _transferCts = cts;
        _transferText = text;
        TransferVisible = true;
        TransferFraction = 0;
        TransferText = string.Format(_l.CurrentCulture, _l[text], string.Empty).Trim();
        PasteBarVisible = false;
        Notify();
        try
        {
            await work(cts.Token, new UiProgress(SynchronizationContext.Current, ShowTransfer));
            EndTransfer();
            await LoadAsync(CurrentPath);
            return true;
        }
        catch (OperationCanceledException)
        {
            EndTransfer();
            _toast.Show(_l["ArchiveCancelled"]);
        }
        catch (Exception ex) when (ex is not ArchivePasswordException)
        {
            _logger.LogError(ex, "Archive operation failed");
            EndTransfer();
            await _dialogs.AlertAsync(_l["Error"], _l[ex is ArchiveDamagedException ? "ErrorArchiveDamaged" : error], _l["Ok"]);
        }
        finally
        {
            if (_transferCts == cts)
                EndTransfer();
        }
        return false;
    }

    private void EndTransfer()
    {
        _transferCts = null;
        TransferVisible = false;
        UpdatePasteBar();
    }

    // ============ Menu general ============

    public async Task MoreMenuAsync()
    {
        var hidden = _settings.ShowHiddenFiles ? _l["ShowHiddenOff"] : _l["ShowHiddenOn"];
        var choice = await _dialogs.ActionSheetAsync(
            _l["More"],
            _l["Cancel"],
            _l["Select"], _l["Filter"], _l["Sort"], hidden, _l["Refresh"], _l["Settings"], _l["About"]);

        if (choice == _l["Select"])
        {
            EnterSelectionMode();
        }
        else if (choice == _l["Filter"])
        {
            await ShowFilterMenuAsync();
        }
        else if (choice == _l["Sort"])
        {
            await ShowSortMenuAsync();
        }
        else if (choice == hidden)
        {
            _settings.ShowHiddenFiles = !_settings.ShowHiddenFiles;
            await LoadAsync(CurrentPath);
        }
        else if (choice == _l["Refresh"])
        {
            await LoadAsync(CurrentPath);
        }
        else if (choice == _l["Settings"])
        {
            await _view.OpenSettingsAsync();
        }
        else if (choice == _l["About"])
        {
            await _view.OpenAboutAsync();
        }
    }

    public async Task ShowSortMenuAsync()
    {
        var options = new Dictionary<string, SortMode>
        {
            [_l["SortNameAsc"]] = SortMode.NameAscending,
            [_l["SortNameDesc"]] = SortMode.NameDescending,
            [_l["SortDateDesc"]] = SortMode.DateDescending,
            [_l["SortDateAsc"]] = SortMode.DateAscending,
            [_l["SortSizeDesc"]] = SortMode.SizeDescending,
            [_l["SortSizeAsc"]] = SortMode.SizeAscending
        };

        var choice = await _dialogs.ActionSheetAsync(_l["Sort"], _l["Cancel"], options.Keys.ToArray());

        if (choice is not null && options.TryGetValue(choice, out var mode))
        {
            _settings.Sort = mode;
            await LoadAsync(CurrentPath);
        }
    }
}
