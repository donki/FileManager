using FileManager.Helpers;
using FileManager.Models;
using FileManager.Services;
using FileManager.ViewModels;
using Microsoft.Extensions.Logging;

namespace FileManager.Pages;

/// <summary>Galeria de fotos: enlace fino con <see cref="GalleryViewModel"/> y <see cref="ZoomState"/>.</summary>
public partial class GalleryPage : ContentPage
{
    /// <summary>Control de la pagina (x:Name) y clave de su descripcion para el lector de pantalla.</summary>
    public static readonly IReadOnlyDictionary<string, string> StaticTexts = new Dictionary<string, string>
    {
        ["BackButton"] = "Back",
        ["PreviousButton"] = "ViewerPrevious",
        ["NextButton"] = "ViewerNext",
        ["ShareButton"] = "Share",
        ["OpenWithButton"] = "OpenWith",
        ["InfoButton"] = "Details",
        ["DeleteButton"] = "Delete",
    };

    private readonly GalleryViewModel _vm;
    private readonly IScreenService _screen;
    private readonly ILocalizationService _l;
    private readonly ZoomState _zoom = new();

    public GalleryPage(IReadOnlyList<FileItem> items, int index, IFileSystemService files, IFileActionsService actions,
        ILocalizationService localization, IToastService toast, IScreenService screen, ILogger logger)
    {
        InitializeComponent();
        _l = localization;
        _screen = screen;
        _vm = new GalleryViewModel(items, index, files, actions, localization, new PageDialogService(this), toast, logger);
        _vm.Changed += (_, _) => Render();
        _vm.CloseRequested += async (_, _) => await CloseAsync();
        Render();
    }

    /// <summary>La logica (para las pruebas).</summary>
    public GalleryViewModel ViewModel => _vm;

    protected override void OnAppearing()
    {
        base.OnAppearing();
        PageTexts.Apply(this, StaticTexts, _l);
        _screen.SetFullScreen(true);
    }

    protected override void OnDisappearing()
    {
        base.OnDisappearing();
        _screen.SetFullScreen(false);
    }

    private void Render()
    {
        _zoom.Reset();
        ApplyZoom();
        Photo.Source = ImageSource.FromFile(_vm.Current.FullPath);
        TitleLabel.Text = _vm.Title;
        CounterLabel.Text = _vm.Counter;
        // Los botones que no llevan a ningun sitio se atenuan.
        PreviousButton.Opacity = _vm.HasPrevious ? 1 : 0.35;
        NextButton.Opacity = _vm.HasNext ? 1 : 0.35;
    }

    private void ApplyZoom()
    {
        Photo.Scale = _zoom.Scale;
        Photo.TranslationX = _zoom.TranslationX;
        Photo.TranslationY = _zoom.TranslationY;
    }

    private void OnStageSizeChanged(object? sender, EventArgs e)
    {
        _zoom.Width = Stage.Width;
        _zoom.Height = Stage.Height;
    }

    private void OnPinchUpdated(object? sender, PinchGestureUpdatedEventArgs e)
    {
        if (e.Status == GestureStatus.Running)
        {
            _zoom.PinchBy(e.Scale);
            ApplyZoom();
        }
    }

    private void OnPanUpdated(object? sender, PanUpdatedEventArgs e)
    {
        switch (e.StatusType)
        {
            case GestureStatus.Started:
                _zoom.PanStarted();
                break;
            case GestureStatus.Running:
                _zoom.PanTo(e.TotalX, e.TotalY);
                ApplyZoom();
                break;
            case GestureStatus.Completed:
            case GestureStatus.Canceled:
                var step = _zoom.PanCompleted();
                if (step == 0 || !_vm.Move(step))
                    ApplyZoom();
                break;
        }
    }

    private void OnDoubleTapped(object? sender, TappedEventArgs e)
    {
        _zoom.DoubleTap();
        ApplyZoom();
    }

    private async void OnBackClicked(object? sender, EventArgs e) => await CloseAsync();

    private void OnPreviousClicked(object? sender, EventArgs e) => _vm.Previous();

    private void OnNextClicked(object? sender, EventArgs e) => _vm.Next();

    private async void OnShareClicked(object? sender, EventArgs e) => await _vm.ShareAsync();

    private async void OnOpenWithClicked(object? sender, EventArgs e) => await _vm.OpenWithAsync();

    private async void OnInfoClicked(object? sender, EventArgs e) => await _vm.DetailsAsync();

    private async void OnDeleteClicked(object? sender, EventArgs e) => await _vm.DeleteAsync();

    private Task CloseAsync() =>
        Navigation.NavigationStack.LastOrDefault() == this ? Navigation.PopAsync() : Task.CompletedTask;
}
