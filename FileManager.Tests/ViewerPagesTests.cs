using FileManager.Helpers;
using FileManager.Models;
using FileManager.Pages;
using FileManager.Services;
using FileManager.Tests.Fakes;
using FileManager.ViewModels;
using Microsoft.Extensions.Logging.Abstractions;

namespace FileManager.Tests;

/// <summary>Abrir fotos, musica y videos desde la lista: visor de la app o «Abrir con».</summary>
public sealed class OpenMediaTests : IDisposable
{
    private readonly TempFolder _tmp = new();
    private readonly RootedFileSystem _fs;
    private readonly MemorySettings _settings = new();
    private readonly LocalizationService _l;
    private readonly FakeActions _actions = new();
    private readonly ScriptedDialogs _dialogs = new();
    private readonly FakeView _view = new();
    private readonly MainViewModel _vm;

    public OpenMediaTests()
    {
        _fs = new RootedFileSystem(_tmp.Path);
        _l = new LocalizationService(_settings, NullLogger<LocalizationService>.Instance);
        _vm = new MainViewModel(_fs, new FileClipboardService(), _actions, new ArchiveService(), _settings, _l, new FakePermissions(), new FakeToast(), _dialogs, _view, NullLogger.Instance);
    }

    public void Dispose() => _tmp.Dispose();

    private FileItem Item(string name) => _vm.Items.Single(i => i.Name == name);

    [Fact]
    public async Task Una_foto_abre_la_galeria_con_las_fotos_de_la_carpeta_en_su_orden()
    {
        _tmp.File("b.jpg");
        _tmp.File("a.png");
        _tmp.File("nota.txt");
        _tmp.File("c.mp4");
        await _vm.AppearingAsync();

        await _vm.ItemTappedAsync(Item("b.jpg"));

        var (kind, items, index) = _view.Viewers.Single();
        Assert.Equal(MediaKind.Image, kind);
        Assert.Equal(new[] { "a.png", "b.jpg" }, items.Select(i => i.Name));
        Assert.Equal(1, index);
        Assert.Empty(_actions.Opened);
    }

    [Theory]
    [InlineData("tema.mp3", MediaKind.Audio)]
    [InlineData("clip.mp4", MediaKind.Video)]
    public async Task Musica_y_videos_abren_su_reproductor(string name, MediaKind expected)
    {
        _tmp.File(name);
        await _vm.AppearingAsync();

        await _vm.ItemTappedAsync(Item(name));

        Assert.Equal(expected, _view.Viewers.Single().Kind);
    }

    [Fact]
    public async Task Con_el_ajuste_apagado_o_sin_visor_lo_abre_otra_app()
    {
        _tmp.File("a.jpg");
        _tmp.File("b.pdf");
        await _vm.AppearingAsync();

        await _vm.ItemTappedAsync(Item("b.pdf"));
        _settings.OpenMediaInApp = false;
        await _vm.ItemTappedAsync(Item("a.jpg"));

        Assert.Empty(_view.Viewers);
        Assert.Equal(2, _actions.Opened.Count);
    }

    [Fact]
    public async Task Un_reciente_de_otra_carpeta_lleva_las_de_su_carpeta()
    {
        _tmp.File("Musica/1.mp3");
        _tmp.File("Musica/2.mp3");
        _tmp.File("Musica/3.ogg");
        await _vm.AppearingAsync();
        var recent = _vm.RecentItems.Count > 0
            ? _vm.RecentItems.First(i => i.Name == "2.mp3")
            : new FileItem { Name = "2.mp3", FullPath = _tmp.Combine("Musica/2.mp3") };

        await _vm.RecentTappedAsync(recent);

        var (kind, items, index) = _view.Viewers.Single();
        Assert.Equal(MediaKind.Audio, kind);
        Assert.Equal(new[] { "1.mp3", "2.mp3", "3.ogg" }, items.Select(i => i.Name));
        Assert.Equal(1, index);
    }

    [Fact]
    public async Task Si_su_carpeta_no_se_puede_leer_va_el_solo()
    {
        await _vm.AppearingAsync();
        _fs.ListError = new UnauthorizedAccessException();
        var lonely = new FileItem { Name = "x.mp3", FullPath = _tmp.Combine("Otra/x.mp3") };

        await _vm.RecentTappedAsync(lonely);

        Assert.Same(lonely, _view.Viewers.Single().Items.Single());
    }

    [Fact]
    public async Task En_la_raiz_del_sistema_de_ficheros_va_el_solo()
    {
        await _vm.AppearingAsync();
        var root = new FileItem { Name = "x.mp3", FullPath = Path.GetPathRoot(_tmp.Path)! };

        await _vm.RecentTappedAsync(root);

        Assert.Same(root, _view.Viewers.Single().Items.Single());
    }

    [Fact]
    public async Task El_menu_ofrece_abrir_con_otra_app_en_fotos_musica_y_videos()
    {
        _tmp.File("a.jpg");
        _tmp.File("b.txt");
        await _vm.AppearingAsync();

        await _vm.ItemMenuAsync(Item("b.txt"));
        Assert.DoesNotContain(_l["OpenWith"], _dialogs.Last.Options);

        _dialogs.Answer(_l["OpenWith"]);
        await _vm.ItemMenuAsync(Item("a.jpg"));
        Assert.Contains(_l["OpenWith"], _dialogs.Last.Options);
        Assert.Equal(_tmp.Combine("a.jpg"), _actions.Opened.Single());
        Assert.Empty(_view.Viewers);

        // «Abrir» lleva al visor.
        _dialogs.Answer(_l["Open"]);
        await _vm.ItemMenuAsync(Item("a.jpg"));
        Assert.Single(_view.Viewers);

        // Con el ajuste apagado «Abrir» ya es otra app: no hace falta la otra opcion.
        _settings.OpenMediaInApp = false;
        await _vm.ItemMenuAsync(Item("a.jpg"));
        Assert.DoesNotContain(_l["OpenWith"], _dialogs.Last.Options);
    }

    [Fact]
    public void El_ajuste_se_guarda_y_esta_activado_por_defecto()
    {
        Preferences.Clear();
        var settings = new SettingsService(NullLogger<SettingsService>.Instance);
        Assert.True(settings.OpenMediaInApp);
        settings.OpenMediaInApp = false;
        Assert.False(new SettingsService(NullLogger<SettingsService>.Instance).OpenMediaInApp);
        Preferences.Clear();

        var vm = new SettingsViewModel(_settings, _l, new FakePermissions(), NullLogger.Instance);
        Assert.True(vm.OpenMediaInApp);
        vm.Loading = true;
        vm.SetOpenMediaInApp(false);
        Assert.True(_settings.OpenMediaInApp);
        vm.Loading = false;
        vm.SetOpenMediaInApp(false);
        Assert.False(_settings.OpenMediaInApp);
    }

    [Fact]
    public void Todos_los_textos_nuevos_estan_en_los_dos_idiomas()
    {
        var keys = new[] { "OpenWith", "ViewerPrevious", "ViewerNext", "PlayerPlay", "PlayerPause", "PlayerCannotPlay",
            "PlayerForegroundOnly", "SettingsOpenMedia", "SettingsOpenMediaHint" };
        foreach (var language in new[] { "es", "en" })
        {
            _l.SetLanguage(language);
            foreach (var key in keys)
                Assert.NotEqual(key, _l[key]);
        }
    }
}

/// <summary>Las pantallas de los visores, de verdad: volcado, botones, gestos y ciclo de vida.</summary>
public sealed class ViewerPagesTests : PageHost
{
    private List<FileItem> Files(params string[] names) =>
        names.Select(n => new FileItem { Name = n, FullPath = Tmp.File(n), Size = 3, Modified = DateTime.Now }).ToList();

    private MainPage Main() => ServiceHelper.GetRequiredService<MainPage>();

    // ---------- Galeria ----------

    private GalleryPage Gallery(int index, params string[] names)
    {
        var page = new GalleryPage(Files(names), index, Files_, Actions, Loc, Toast, Screen, NullLogger.Instance);
        return page;
    }

    private IFileSystemService Files_ => ServiceHelper.GetRequiredService<IFileSystemService>();

    [Fact]
    public void La_galeria_ensena_la_foto_su_nombre_y_su_posicion()
    {
        var page = Gallery(1, "a.jpg", "b.jpg", "c.jpg");
        Invoke(page, "OnAppearing");

        Assert.Equal("b.jpg", Named<Label>(page, "TitleLabel").Text);
        Assert.Equal("2 / 3", Named<Label>(page, "CounterLabel").Text);
        Assert.Equal(Tmp.Combine("b.jpg"), ((FileImageSource)Named<Image>(page, "Photo").Source).File);
        Assert.True(Screen.FullScreen);
        foreach (var (name, key) in GalleryPage.StaticTexts)
            Assert.Equal(L(key), SemanticProperties.GetDescription(Named<ImageButton>(page, name)));

        Invoke(page, "OnDisappearing");
        Assert.False(Screen.FullScreen);
    }

    [Fact]
    public void Los_botones_pasan_de_foto_y_se_atenuan_en_los_extremos()
    {
        var page = Gallery(0, "a.jpg", "b.jpg");

        Assert.Equal(0.35, Named<ImageButton>(page, "PreviousButton").Opacity);
        Click(page, "NextButton");
        Assert.Equal("b.jpg", page.ViewModel.Title);
        Assert.Equal(0.35, Named<ImageButton>(page, "NextButton").Opacity);
        Assert.Equal(1, Named<ImageButton>(page, "PreviousButton").Opacity);
        Click(page, "PreviousButton");
        Assert.Equal("a.jpg", page.ViewModel.Title);
    }

    [Fact]
    public void Gestos_ampliar_arrastrar_y_deslizar()
    {
        var page = Gallery(0, "a.jpg", "b.jpg");
        var photo = Named<Image>(page, "Photo");
        var stage = Named<Grid>(page, "Stage");
        stage.Layout(new Rect(0, 0, 400, 800));
        Invoke(page, "OnStageSizeChanged", stage, EventArgs.Empty);

        // Pellizco: solo cuenta mientras dura.
        Invoke(page, "OnPinchUpdated", stage, new PinchGestureUpdatedEventArgs(GestureStatus.Started));
        Invoke(page, "OnPinchUpdated", stage, new PinchGestureUpdatedEventArgs(GestureStatus.Running, 2, new Point(200, 400)));
        Assert.Equal(2, photo.Scale);

        // Ampliada, arrastrar mueve la foto y no pasa de foto.
        Invoke(page, "OnPanUpdated", stage, new PanUpdatedEventArgs(GestureStatus.Started, 1));
        Invoke(page, "OnPanUpdated", stage, new PanUpdatedEventArgs(GestureStatus.Running, 1, -100, 50));
        Assert.Equal(-100, photo.TranslationX);
        Assert.Equal(50, photo.TranslationY);
        Invoke(page, "OnPanUpdated", stage, new PanUpdatedEventArgs(GestureStatus.Completed, 1));
        Assert.Equal("a.jpg", page.ViewModel.Title);

        // Doble toque: vuelve a entera.
        Invoke(page, "OnDoubleTapped", stage, new TappedEventArgs(null));
        Assert.Equal(1, photo.Scale);

        // Entera, deslizar a la izquierda pasa a la siguiente.
        Invoke(page, "OnPanUpdated", stage, new PanUpdatedEventArgs(GestureStatus.Started, 2));
        Invoke(page, "OnPanUpdated", stage, new PanUpdatedEventArgs(GestureStatus.Running, 2, -150, 0));
        Assert.Equal(-150, photo.TranslationX);
        Invoke(page, "OnPanUpdated", stage, new PanUpdatedEventArgs(GestureStatus.Completed, 2));
        Assert.Equal("b.jpg", page.ViewModel.Title);
        Assert.Equal(0, photo.TranslationX);

        // En la ultima, deslizar otra vez no pasa: la foto vuelve a su sitio.
        Invoke(page, "OnPanUpdated", stage, new PanUpdatedEventArgs(GestureStatus.Started, 3));
        Invoke(page, "OnPanUpdated", stage, new PanUpdatedEventArgs(GestureStatus.Running, 3, -150, 0));
        Invoke(page, "OnPanUpdated", stage, new PanUpdatedEventArgs(GestureStatus.Canceled, 3));
        Assert.Equal("b.jpg", page.ViewModel.Title);
        Assert.Equal(0, photo.TranslationX);
    }

    [Fact]
    public async Task Compartir_abrir_con_e_informacion()
    {
        var page = Gallery(0, "a.jpg");

        Click(page, "ShareButton");
        await Until(() => Actions.Shared.Count == 1, "compartir");

        Click(page, "OpenWithButton");
        await Until(() => Actions.Opened.Count == 1, "abrir con");

        Click(page, "InfoButton");
        var text = await AnswerDialog(page, L("Close"));
        Assert.Contains("a.jpg", text);
    }

    [Fact]
    public async Task Borrar_la_ultima_foto_cierra_la_galeria()
    {
        var main = Main();
        var nav = new NavigationPage(main);
        var page = Gallery(0, "a.jpg");
        await nav.PushAsync(page, false);

        Click(page, "DeleteButton");
        await AnswerDialog(page, L("Delete"));

        await Until(() => nav.Navigation.NavigationStack.Count == 1, "cerrar la galeria");
        Assert.False(File.Exists(Tmp.Combine("a.jpg")));
    }

    [Fact]
    public async Task Atras_cierra_la_galeria()
    {
        var nav = new NavigationPage(Main());
        var page = Gallery(0, "a.jpg");
        await nav.PushAsync(page, false);

        Click(page, "BackButton");
        await Until(() => nav.Navigation.NavigationStack.Count == 1, "volver");

        // Ya fuera de la pila, atras no hace nada.
        Click(page, "BackButton");
        await Settle();
        Assert.Single(nav.Navigation.NavigationStack);
    }

    // ---------- Musica ----------

    private AudioPlayerPage Audio(int index, params string[] names) =>
        new(Files(names), index, Player, Actions, Loc, NullLogger.Instance);

    [Fact]
    public void La_musica_empieza_al_aparecer_y_se_vuelca_en_los_controles()
    {
        var page = Audio(0, "a.mp3", "b.mp3");
        Invoke(page, "OnAppearing");

        Assert.Equal(Tmp.Combine("a.mp3"), Player.Opened.Single());
        Assert.Equal("a.mp3", Named<Label>(page, "TitleLabel").Text);
        Assert.Equal("1 / 2", Named<Label>(page, "CounterLabel").Text);
        Assert.Equal("3:00", Named<Label>(page, "DurationLabel").Text);
        Assert.Equal("0:00", Named<Label>(page, "PositionLabel").Text);
        Assert.Equal(180, Named<Slider>(page, "ProgressSlider").Maximum);
        Assert.True(Named<Slider>(page, "ProgressSlider").IsEnabled);
        Assert.Equal("ic_pause_w.png", ((FileImageSource)Named<ImageButton>(page, "PlayButton").Source).File);
        Assert.Equal(L("PlayerForegroundOnly"), Named<Label>(page, "BackgroundHint").Text);
        Assert.Equal(L("ViewerNext"), SemanticProperties.GetDescription(Named<ImageButton>(page, "NextButton")));
        Assert.True(page.Controls.TimerRunning);
        Assert.Equal(0.4, Named<ImageButton>(page, "PreviousButton").Opacity);
        Assert.Equal(1, Named<ImageButton>(page, "NextButton").Opacity);

        // Volver a aparecer (tras «Abrir con») no la vuelve a cargar.
        Invoke(page, "OnAppearing");
        Assert.Single(Player.Opened);
    }

    [Fact]
    public void Botones_y_barra_de_la_musica()
    {
        var page = Audio(0, "a.mp3", "b.mp3");
        Invoke(page, "OnAppearing");
        var slider = Named<Slider>(page, "ProgressSlider");

        Click(page, "PlayButton");
        Assert.False(page.ViewModel.IsPlaying);
        Assert.Equal("ic_play_w.png", ((FileImageSource)Named<ImageButton>(page, "PlayButton").Source).File);

        Click(page, "NextButton");
        Assert.Equal("b.mp3", Named<Label>(page, "TitleLabel").Text);
        Click(page, "PreviousButton");
        Assert.Equal("a.mp3", Named<Label>(page, "TitleLabel").Text);

        // Arrastrar: se ve el tiempo y salta al soltar.
        ((ISlider)slider).DragStarted();
        slider.Value = 90;
        Assert.Equal("1:30", Named<Label>(page, "PositionLabel").Text);
        Assert.Empty(Player.Seeks);
        ((ISlider)slider).DragCompleted();
        Assert.Equal(TimeSpan.FromSeconds(90), Player.Seeks.Single());

        // Un toque en la barra salta en el acto.
        slider.Value = 30;
        Assert.Equal(TimeSpan.FromSeconds(30), Player.Seeks[^1]);

        // El reloj mueve la barra.
        Player.Position = TimeSpan.FromSeconds(42);
        page.ViewModel.Tick();
        Assert.Equal(42, slider.Value);
        Assert.Equal(1, Named<ImageButton>(page, "PreviousButton").Opacity);
    }

    [Fact]
    public async Task Al_salir_de_la_musica_se_para_y_se_suelta()
    {
        var nav = new NavigationPage(Main());
        var page = Audio(0, "a.mp3");
        await nav.PushAsync(page, false);
        Invoke(page, "OnAppearing");

        // Otra pagina encima (o la app de fondo): se pausa pero no se suelta.
        Invoke(page, "OnDisappearing");
        Assert.False(page.ViewModel.IsPlaying);
        Assert.False(page.Controls.TimerRunning);
        Invoke(page, "OnNavigatedFrom", new object?[] { null });
        Assert.Equal(0, Player.Disposals);

        Click(page, "BackButton");
        await Until(() => nav.Navigation.NavigationStack.Count == 1, "volver");
        Assert.Equal(1, Player.Disposals);
    }

    [Fact]
    public async Task Atras_del_sistema_tambien_suelta_la_musica()
    {
        var nav = new NavigationPage(Main());
        var page = Audio(0, "a.mp3");
        await nav.PushAsync(page, false);
        Invoke(page, "OnAppearing");

        await nav.PopAsync(false);
        Invoke(page, "OnNavigatedFrom", new object?[] { null });

        Assert.Equal(1, Player.Disposals);
    }

    [Fact]
    public async Task La_musica_se_abre_con_otra_app_y_si_falla_se_cierra()
    {
        var nav = new NavigationPage(Main());
        var page = Audio(0, "a.mp3");
        await nav.PushAsync(page, false);
        Invoke(page, "OnAppearing");

        Click(page, "OpenWithButton");
        await Until(() => Actions.Opened.Count == 1, "abrir con");

        Player.FailOnOpen = true;
        page.ViewModel.Next(); // no hay siguiente: nada
        page.ViewModel.Start();
        await AnswerDialog(page, L("Close"));
        await Until(() => nav.Navigation.NavigationStack.Count == 1, "cerrar");
    }

    // ---------- Video ----------

    private VideoPlayerPage Video(int index, params string[] names) =>
        new(Files(names), index, Actions, Loc, Screen, NullLogger.Instance);

    private Controls.VideoSurface Surface(VideoPlayerPage page) => Named<Controls.VideoSurface>(page, "Surface");

    [Fact]
    public void El_video_va_a_pantalla_completa_gira_y_lo_deja_todo_al_salir()
    {
        var page = Video(0, "a.mp4", "b.mp4");
        var engine = new FakeMediaPlayer { Width = 1920, Height = 1080 };
        Surface(page).Engine = engine;

        Invoke(page, "OnAppearing");
        Assert.True(Screen.FullScreen);
        Assert.True(Screen.ScreenOn);
        Assert.Equal(ScreenOrientation.Landscape, Screen.Orientation);
        Assert.Equal(Tmp.Combine("a.mp4"), engine.Opened.Single());
        Assert.Equal("a.mp4", Named<Label>(page, "TitleLabel").Text);
        Assert.Equal(L("OpenWith"), SemanticProperties.GetDescription(Named<ImageButton>(page, "OpenWithButton")));

        Click(page, "NextButton");
        Assert.Equal("b.mp4", Named<Label>(page, "TitleLabel").Text);

        Invoke(page, "OnDisappearing");
        Assert.False(Screen.FullScreen);
        Assert.False(Screen.ScreenOn);
        Assert.Equal(ScreenOrientation.Any, Screen.Orientation);
    }

    [Fact]
    public void Un_toque_en_el_video_oculta_y_ensena_los_controles()
    {
        var page = Video(0, "a.mp4");
        Assert.True(page.ControlsVisible);

        Invoke(page, "OnSurfaceTapped", new BoxView(), new TappedEventArgs(null));
        Assert.False(page.ControlsVisible);
        Assert.False(Named<View>(page, "BottomBar").IsVisible);

        Invoke(page, "OnSurfaceTapped", new BoxView(), new TappedEventArgs(null));
        Assert.True(page.ControlsVisible);
    }

    [Fact]
    public async Task Atras_del_video_lo_suelta()
    {
        var nav = new NavigationPage(Main());
        var page = Video(0, "a.mp4");
        var engine = new FakeMediaPlayer();
        Surface(page).Engine = engine;
        await nav.PushAsync(page, false);
        Invoke(page, "OnAppearing");

        Click(page, "OpenWithButton");
        await Until(() => Actions.Opened.Count == 1, "abrir con");

        Invoke(page, "OnNavigatedFrom", new object?[] { null });
        Assert.Equal(0, engine.Disposals);

        Click(page, "BackButton");
        await Until(() => nav.Navigation.NavigationStack.Count == 1, "volver");
        Assert.Equal(1, engine.Disposals);

        Invoke(page, "OnNavigatedFrom", new object?[] { null });
        Assert.Equal(1, engine.Disposals);
    }

    [Fact]
    public async Task Un_video_que_no_se_puede_ver_se_cierra()
    {
        var nav = new NavigationPage(Main());
        var page = Video(0, "a.mp4");
        Surface(page).Engine = new FakeMediaPlayer { FailOnOpen = true };
        await nav.PushAsync(page, false);
        Invoke(page, "OnAppearing");

        await AnswerDialog(page, L("Close"));

        await Until(() => nav.Navigation.NavigationStack.Count == 1, "cerrar");
    }

    // ---------- Desde la pantalla principal ----------

    [Theory]
    [InlineData(MediaKind.Image, typeof(GalleryPage))]
    [InlineData(MediaKind.Audio, typeof(AudioPlayerPage))]
    [InlineData(MediaKind.Video, typeof(VideoPlayerPage))]
    public async Task La_pantalla_principal_abre_cada_visor(MediaKind kind, Type pageType)
    {
        var main = Main();
        var nav = new NavigationPage(main);

        await main.OpenViewerAsync(kind, Files("x.bin"), 0);

        Assert.IsType(pageType, nav.CurrentPage);
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => main.OpenViewerAsync(MediaKind.None, Files("y.bin"), 0));
    }

    [Fact]
    public async Task Tocar_una_foto_de_la_lista_abre_la_galeria()
    {
        Tmp.File("playa.jpg");
        var main = Main();
        var nav = new NavigationPage(main);
        Invoke(main, "OnAppearing");
        await Settle();

        var vm = (MainViewModel)typeof(MainPage).GetField("_vm", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.GetValue(main)!;
        await Until(() => vm.Items.Any(i => i.Name == "playa.jpg"), "la lista");
        await vm.ItemTappedAsync(vm.Items.Single(i => i.Name == "playa.jpg"));

        var gallery = Assert.IsType<GalleryPage>(nav.CurrentPage);
        Assert.Equal("playa.jpg", gallery.ViewModel.Title);
    }

    // ---------- Configuracion ----------

    [Fact]
    public void El_interruptor_de_los_visores_se_vuelca_y_guarda()
    {
        Settings.OpenMediaInApp = false;
        var page = ServiceHelper.GetRequiredService<SettingsPage>();
        Invoke(page, "OnAppearing");

        var toggle = Named<Switch>(page, "OpenMediaSwitch");
        Assert.False(toggle.IsToggled);
        Assert.Equal(L("SettingsOpenMedia"), Named<Label>(page, "OpenMediaLabel").Text);

        toggle.IsToggled = true;
        Assert.True(Settings.OpenMediaInApp);
    }
}
