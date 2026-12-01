using FileManager.Helpers;
using FileManager.Models;
using FileManager.Services;
using FileManager.ViewModels;
using Microsoft.Extensions.Logging;

namespace FileManager.Pages;

/// <summary>
/// Reproductor de video a pantalla completa: enlace fino con <see cref="PlayerViewModel"/>. Gira la
/// pantalla segun el video, la mantiene encendida mientras tanto y lo deja todo como estaba al salir.
/// </summary>
public partial class VideoPlayerPage : ContentPage
{
    public static readonly IReadOnlyDictionary<string, string> StaticTexts = new Dictionary<string, string>
    {
        ["BackButton"] = "Back",
        ["OpenWithButton"] = "OpenWith",
    };

    private readonly PlayerViewModel _vm;
    private readonly PlayerControls _controls;
    private readonly IScreenService _screen;
    private readonly ILocalizationService _l;
    private Window? _window;

    public VideoPlayerPage(IReadOnlyList<FileItem> items, int index, IFileActionsService actions,
        ILocalizationService localization, IScreenService screen, ILogger logger)
    {
        InitializeComponent();
        _l = localization;
        _screen = screen;
        _vm = new PlayerViewModel(items, index, MediaKind.Video, Surface, localization, new PageDialogService(this), actions, logger,
            action => Dispatcher.Dispatch(action));
        _controls = new PlayerControls(_vm, Dispatcher, ProgressSlider, PositionLabel, DurationLabel, PlayButton, PreviousButton, NextButton, key => _l[key]);
        _vm.Changed += (_, _) => Render();
        _vm.CloseRequested += async (_, _) => await CloseAsync();
        _vm.OrientationWanted += (_, orientation) => _screen.SetOrientation(orientation);
        Render();
    }

    public PlayerViewModel ViewModel => _vm;

    /// <summary>Los controles se ven (un toque en el video los oculta o los ensena).</summary>
    public bool ControlsVisible => TopBar.IsVisible;

    protected override void OnAppearing()
    {
        base.OnAppearing();
        PageTexts.Apply(this, StaticTexts, _l);
        _screen.SetFullScreen(true);
        _screen.KeepScreenOn(true);
        _window = Window;
        if (_window is not null)
            _window.Stopped += OnWindowStopped;
        _controls.Start();
        if (!_vm.IsReady)
            _vm.Start();
    }

    protected override void OnDisappearing()
    {
        base.OnDisappearing();
        if (_window is not null)
            _window.Stopped -= OnWindowStopped;
        _controls.Stop();
        _vm.Suspend();
        _screen.KeepScreenOn(false);
        _screen.SetOrientation(ScreenOrientation.Any);
        _screen.SetFullScreen(false);
    }

    protected override void OnNavigatedFrom(NavigatedFromEventArgs args)
    {
        base.OnNavigatedFrom(args);
        if (!Navigation.NavigationStack.Contains(this))
            _vm.Stop();
    }

    private void OnWindowStopped(object? sender, EventArgs e) => _vm.Suspend();

    private void Render()
    {
        TitleLabel.Text = _vm.Title;
        CounterLabel.Text = _vm.Counter;
        _controls.Render();
    }

    private void OnSurfaceTapped(object? sender, TappedEventArgs e) =>
        TopBar.IsVisible = BottomBar.IsVisible = !TopBar.IsVisible;

    private async void OnBackClicked(object? sender, EventArgs e) => await CloseAsync();

    private async void OnOpenWithClicked(object? sender, EventArgs e) => await _vm.OpenWithAsync();

    private Task CloseAsync()
    {
        _vm.Stop();
        return Navigation.NavigationStack.LastOrDefault() == this ? Navigation.PopAsync() : Task.CompletedTask;
    }
}
