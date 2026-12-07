using FileManager.Helpers;
using FileManager.Models;
using FileManager.Services;
using FileManager.ViewModels;
using Microsoft.Extensions.Logging;

namespace FileManager.Pages;

/// <summary>
/// Reproductor de musica: enlace fino con <see cref="PlayerViewModel"/>. Suena solo con la pantalla
/// delante: al salir de ella o de la app se para (sin servicio en segundo plano).
/// </summary>
public partial class AudioPlayerPage : ContentPage
{
    public static readonly IReadOnlyDictionary<string, string> StaticTexts = new Dictionary<string, string>
    {
        ["BackButton"] = "Back",
        ["OpenWithButton"] = "OpenWith",
        ["BackgroundHint"] = "PlayerForegroundOnly",
    };

    private readonly PlayerViewModel _vm;
    private readonly PlayerControls _controls;
    private readonly ILocalizationService _l;
    private Window? _window;

    public AudioPlayerPage(IReadOnlyList<FileItem> items, int index, IMediaPlayer player, IFileActionsService actions,
        ILocalizationService localization, ILogger logger, ISettingsService? settings = null)
    {
        InitializeComponent();
        _l = localization;
        _vm = new PlayerViewModel(items, index, MediaKind.Audio, player, localization, new PageDialogService(this), actions, logger,
            action => Dispatcher.Dispatch(action), () => settings?.ContinueAfterSong ?? true);
        _controls = new PlayerControls(_vm, Dispatcher, ProgressSlider, PositionLabel, DurationLabel, PlayButton, PreviousButton, NextButton, key => _l[key]);
        _vm.Changed += (_, _) => Render();
        _vm.CloseRequested += async (_, _) => await CloseAsync();
        Render();
    }

    public PlayerViewModel ViewModel => _vm;

    public PlayerControls Controls => _controls;

    protected override void OnAppearing()
    {
        base.OnAppearing();
        PageTexts.Apply(this, StaticTexts, _l);
        // Al ir a segundo plano (otra app, pantalla apagada) se pausa.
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
    }

    protected override void OnNavigatedFrom(NavigatedFromEventArgs args)
    {
        base.OnNavigatedFrom(args);
        // Fuera de la pila (atras del sistema o de la barra): se para y se suelta el reproductor.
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

    private async void OnBackClicked(object? sender, EventArgs e) => await CloseAsync();

    private async void OnOpenWithClicked(object? sender, EventArgs e) => await _vm.OpenWithAsync();

    private Task CloseAsync()
    {
        _vm.Stop();
        return Navigation.NavigationStack.LastOrDefault() == this ? Navigation.PopAsync() : Task.CompletedTask;
    }
}
