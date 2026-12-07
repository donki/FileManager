using FileManager.Controls;
using FileManager.Helpers;
using FileManager.Models;
using FileManager.Services;
using FileManager.Tests.Fakes;
using FileManager.ViewModels;
using Microsoft.Extensions.Logging.Abstractions;

namespace FileManager.Tests;

/// <summary>Que abren los visores y con que lista: tipos, orden de la carpeta y tiempos.</summary>
public sealed class MediaTypesTests
{
    private static FileItem F(string name, bool dir = false) =>
        new() { Name = name, FullPath = "/sdcard/Carpeta/" + name, IsDirectory = dir };

    [Theory]
    [InlineData("foto.jpg", MediaKind.Image)]
    [InlineData("FOTO.JPEG", MediaKind.Image)]
    [InlineData("captura.png", MediaKind.Image)]
    [InlineData("animada.gif", MediaKind.Image)]
    [InlineData("movil.heic", MediaKind.Image)]
    [InlineData("imagen.webp", MediaKind.Image)]
    [InlineData("viejo.bmp", MediaKind.Image)]
    [InlineData("cancion.mp3", MediaKind.Audio)]
    [InlineData("cancion.M4A", MediaKind.Audio)]
    [InlineData("cancion.ogg", MediaKind.Audio)]
    [InlineData("cancion.flac", MediaKind.Audio)]
    [InlineData("cancion.wav", MediaKind.Audio)]
    [InlineData("nota.opus", MediaKind.Audio)]
    [InlineData("clip.mp4", MediaKind.Video)]
    [InlineData("clip.mkv", MediaKind.Video)]
    [InlineData("clip.webm", MediaKind.Video)]
    [InlineData("clip.3gp", MediaKind.Video)]
    [InlineData("clip.mov", MediaKind.Video)]
    // AVI y FLV los lee ExoPlayer.
    [InlineData("clip.avi", MediaKind.Video)]
    [InlineData("clip.flv", MediaKind.Video)]
    // Lo que ExoPlayer no lee o no es multimedia: otra app.
    [InlineData("clip.wmv", MediaKind.None)]
    [InlineData("dibujo.svg", MediaKind.None)]
    [InlineData("escaneo.tiff", MediaKind.None)]
    [InlineData("musica.mid", MediaKind.None)]
    [InlineData("informe.pdf", MediaKind.None)]
    [InlineData("sin-extension", MediaKind.None)]
    public void Cada_tipo_tiene_su_visor(string name, MediaKind kind)
    {
        Assert.Equal(kind, MediaTypes.KindOf(F(name)));
    }

    [Fact]
    public void Las_carpetas_no_se_abren_en_un_visor()
    {
        Assert.Equal(MediaKind.None, MediaTypes.KindOf(F("Fotos.jpg", dir: true)));
    }

    [Fact]
    public void La_lista_son_los_del_mismo_tipo_en_el_orden_de_la_carpeta()
    {
        var items = new[] { F("Sub", true), F("c.jpg"), F("nota.txt"), F("a.png"), F("clip.mp4"), F("b.jpg") };

        var (list, index) = MediaTypes.Playlist(items, items[3]);

        Assert.Equal(new[] { "c.jpg", "a.png", "b.jpg" }, list.Select(i => i.Name));
        Assert.Equal(1, index);
        Assert.Same(items[3], list[index]);
    }

    [Fact]
    public void Un_elemento_igual_por_ruta_vale_y_se_queda_el_que_se_toco()
    {
        var items = new[] { F("a.mp3"), F("b.mp3") };
        var touched = F("b.mp3");

        var (list, index) = MediaTypes.Playlist(items, touched);

        Assert.Equal(1, index);
        Assert.Same(touched, list[1]);
    }

    [Fact]
    public void Si_no_esta_en_la_lista_va_el_solo()
    {
        var other = F("lejos.mp4");

        var (list, index) = MediaTypes.Playlist(new[] { F("a.mp4") }, other);

        Assert.Same(other, Assert.Single(list));
        Assert.Equal(0, index);
    }

    [Theory]
    [InlineData(0, "0:00")]
    [InlineData(5, "0:05")]
    [InlineData(65, "1:05")]
    [InlineData(600, "10:00")]
    [InlineData(3600, "1:00:00")]
    [InlineData(3725, "1:02:05")]
    [InlineData(-3, "0:00")]
    public void Los_tiempos_se_escriben_como_en_un_reproductor(int seconds, string text)
    {
        Assert.Equal(text, MediaTypes.FormatTime(TimeSpan.FromSeconds(seconds)));
    }

    [Theory]
    [InlineData("video/av01", "AV1")]
    [InlineData("video/x-vnd.on2.vp9", "VP9")]
    [InlineData("VIDEO/HEVC", "HEVC (H.265)")]
    [InlineData("video/avc", "H.264")]
    [InlineData("audio/opus", "Opus")]
    [InlineData("audio/mp4a-latm", "AAC")]
    [InlineData("video/x-unknown", "X-UNKNOWN")]
    [InlineData("raro", "RARO")]
    [InlineData(null, null)]
    [InlineData(" ", null)]
    public void Los_formatos_se_nombran_como_se_conocen(string? mime, string? name)
    {
        Assert.Equal(name, MediaTypes.CodecName(mime));
    }
}

/// <summary>Pellizcar, doble toque, arrastrar y deslizar para pasar de foto.</summary>
public sealed class ZoomStateTests
{
    private static ZoomState Zoom() => new() { Width = 400, Height = 800 };

    [Fact]
    public void Empieza_entera()
    {
        var z = Zoom();
        Assert.Equal(1, z.Scale);
        Assert.False(z.IsZoomed);
    }

    [Fact]
    public void El_pellizco_amplia_con_topes()
    {
        var z = Zoom();
        z.PinchBy(2);
        Assert.Equal(2, z.Scale);
        Assert.True(z.IsZoomed);
        z.PinchBy(10);
        Assert.Equal(ZoomState.MaxScale, z.Scale);
        z.PinchBy(0.01);
        Assert.Equal(ZoomState.MinScale, z.Scale);
        z.PinchBy(0); // un aviso raro no cambia nada
        z.PinchBy(-1);
        Assert.Equal(1, z.Scale);
    }

    [Fact]
    public void El_doble_toque_amplia_y_vuelve()
    {
        var z = Zoom();
        z.DoubleTap();
        Assert.Equal(ZoomState.DoubleTapScale, z.Scale);
        z.PanStarted();
        z.PanTo(50, 50);
        z.DoubleTap();
        Assert.Equal(1, z.Scale);
        Assert.Equal(0, z.TranslationX);
        Assert.Equal(0, z.TranslationY);
    }

    [Fact]
    public void Ampliada_se_arrastra_sin_salirse_y_no_pasa_de_foto()
    {
        var z = Zoom();
        z.PinchBy(2); // tope: la mitad de lo que crece, 200 de lado y 400 de alto

        z.PanStarted();
        z.PanTo(150, -100);
        Assert.Equal(150, z.TranslationX);
        Assert.Equal(-100, z.TranslationY);

        z.PanTo(-1000, 1000);
        Assert.Equal(-200, z.TranslationX);
        Assert.Equal(400, z.TranslationY);

        Assert.Equal(0, z.PanCompleted());
        Assert.Equal(-200, z.TranslationX); // se queda donde se dejo

        // El siguiente arrastre sigue desde ahi.
        z.PanStarted();
        z.PanTo(100, 0);
        Assert.Equal(-100, z.TranslationX);

        // Al reducir, se recoloca dentro.
        z.PinchBy(0.5);
        Assert.Equal(0, z.TranslationX);
        Assert.Equal(0, z.TranslationY);
    }

    [Theory]
    [InlineData(-100, 1)]   // hacia la izquierda: la siguiente
    [InlineData(100, -1)]   // hacia la derecha: la anterior
    [InlineData(-50, 0)]    // poco: se queda
    [InlineData(60, 0)]
    public void Entera_deslizar_de_lado_pasa_de_foto(double dx, int step)
    {
        var z = Zoom();
        z.PanStarted();
        z.PanTo(dx, 300);
        Assert.Equal(dx, z.TranslationX);
        Assert.Equal(0, z.TranslationY); // entera solo se mueve de lado

        Assert.Equal(step, z.PanCompleted());
        Assert.Equal(0, z.TranslationX);
    }

    [Fact]
    public void Sin_medidas_no_pasa_de_foto()
    {
        var z = new ZoomState();
        z.PanTo(-500, 0);
        Assert.Equal(0, z.PanCompleted());
    }
}

/// <summary>El reproductor sin plataforma, la pantalla sin plataforma y el control del video.</summary>
public sealed class MediaPlatformTests
{
    [Fact]
    public void Sin_plataforma_nada_suena_y_avisa_de_que_no_puede()
    {
        using var player = new NoMediaPlayer();
        var failed = 0;
        player.Failed += (_, _) => failed++;
        player.Prepared += (_, _) => throw new InvalidOperationException();
        player.Completed += (_, _) => throw new InvalidOperationException();
        player.Prepared -= (_, _) => { };
        player.Completed -= (_, _) => { };

        player.Open("/a.mp3");
        player.Play();
        player.Pause();
        player.SeekTo(TimeSpan.FromSeconds(1));

        Assert.Equal(1, failed);
        Assert.Null(player.UnsupportedFormat);
        Assert.False(player.IsPlaying);
        Assert.Equal(TimeSpan.Zero, player.Position);
        Assert.Equal(TimeSpan.Zero, player.Duration);
        Assert.Equal(0, player.VideoWidth);
        Assert.Equal(0, player.VideoHeight);

        var screen = new NoScreenService();
        screen.SetFullScreen(true);
        screen.SetOrientation(ScreenOrientation.Landscape);
        screen.KeepScreenOn(true);
    }

    [Fact]
    public void El_control_del_video_guarda_el_fichero_hasta_tener_reproductor_y_luego_lo_pasa_todo()
    {
        var surface = new VideoSurface();
        var events = new List<string>();
        surface.Prepared += (_, _) => events.Add("prepared");
        surface.Completed += (_, _) => events.Add("completed");
        surface.Failed += (_, _) => events.Add("failed");

        // Sin reproductor: no hace nada y lo pedido se guarda.
        surface.Open("/v.mp4");
        surface.Play();
        surface.Pause();
        surface.SeekTo(TimeSpan.FromSeconds(3));
        Assert.False(surface.IsPlaying);
        Assert.Equal(TimeSpan.Zero, surface.Position);
        Assert.Equal(TimeSpan.Zero, surface.Duration);
        Assert.Equal(0, surface.VideoWidth);
        Assert.Equal(0, surface.VideoHeight);
        Assert.Null(surface.UnsupportedFormat);

        var engine = new FakeMediaPlayer { AutoPrepare = false, Width = 1920, Height = 1080, UnsupportedFormat = "VP9" };
        surface.Engine = engine;
        surface.Engine = engine; // el mismo otra vez no hace nada
        Assert.Equal(new[] { "/v.mp4" }, engine.Opened);

        surface.Open("/w.mp4");
        Assert.Equal("/w.mp4", engine.Opened[^1]);
        engine.RaisePrepared();
        engine.RaiseCompleted();
        engine.RaiseFailed();
        Assert.Equal(new[] { "prepared", "completed", "failed" }, events);

        surface.Play();
        Assert.True(surface.IsPlaying);
        surface.SeekTo(TimeSpan.FromSeconds(7));
        Assert.Equal(TimeSpan.FromSeconds(7), surface.Position);
        Assert.Equal(engine.Length, surface.Duration);
        Assert.Equal(1920, surface.VideoWidth);
        Assert.Equal(1080, surface.VideoHeight);
        Assert.Equal("VP9", surface.UnsupportedFormat);
        surface.Pause();
        Assert.Equal(1, engine.Pauses);

        // Al soltarlo deja de escuchar al reproductor y lo suelta.
        surface.Dispose();
        Assert.Null(surface.Engine);
        Assert.Equal(1, engine.Disposals);
        engine.RaisePrepared();
        Assert.Equal(3, events.Count);
    }
}

/// <summary>La logica del reproductor de musica y de video con un reproductor de mentira.</summary>
public sealed class PlayerViewModelTests
{
    private readonly MemorySettings _settings = new();
    private readonly LocalizationService _l;
    private readonly ScriptedDialogs _dialogs = new();
    private readonly FakeActions _actions = new();
    private readonly FakeMediaPlayer _player = new();

    public PlayerViewModelTests() => _l = new LocalizationService(_settings, NullLogger<LocalizationService>.Instance);

    private static IReadOnlyList<FileItem> Songs(params string[] names) =>
        names.Select(n => new FileItem { Name = n, FullPath = "/sdcard/Musica/" + n }).ToList();

    private PlayerViewModel Vm(MediaKind kind = MediaKind.Audio, int index = 0, params string[] names) =>
        new(Songs(names.Length == 0 ? new[] { "a.mp3", "b.mp3", "c.mp3" } : names), index, kind, _player, _l, _dialogs, _actions, NullLogger.Instance);

    [Fact]
    public void Sin_nada_que_reproducir_no_se_crea()
    {
        Assert.Throws<ArgumentException>(() =>
            new PlayerViewModel(Array.Empty<FileItem>(), 0, MediaKind.Audio, _player, _l, _dialogs, _actions, NullLogger.Instance));
    }

    [Fact]
    public void Al_empezar_carga_la_elegida_y_suena()
    {
        var vm = Vm(index: 1);
        var changes = 0;
        vm.Changed += (_, _) => changes++;

        vm.Start();

        Assert.Equal("/sdcard/Musica/b.mp3", _player.Opened.Single());
        Assert.True(vm.IsReady);
        Assert.True(vm.IsPlaying);
        Assert.Equal(1, _player.Plays);
        Assert.Equal("b.mp3", vm.Title);
        Assert.Equal("2 / 3", vm.Counter);
        Assert.Equal("ic_pause_w.png", vm.PlayIcon);
        Assert.Equal(_l["PlayerPause"], vm.PlayDescription);
        Assert.Equal("3:00", vm.DurationText);
        Assert.Equal(180, vm.DurationSeconds);
        Assert.True(vm.HasPrevious);
        Assert.True(vm.HasNext);
        Assert.True(changes >= 2);
        Assert.Equal(MediaKind.Audio, vm.Kind);
        Assert.Equal(3, vm.Items.Count);
    }

    [Fact]
    public void Un_indice_fuera_de_rango_se_ajusta()
    {
        Assert.Equal(2, Vm(index: 9).Index);
        Assert.Equal(0, Vm(index: -4).Index);
    }

    [Fact]
    public void Reproducir_y_pausar()
    {
        var vm = Vm();
        vm.TogglePlay(); // aun sin cargar: nada
        Assert.Equal(0, _player.Plays);

        vm.Start();
        vm.TogglePlay();
        Assert.False(vm.IsPlaying);
        Assert.Equal("ic_play_w.png", vm.PlayIcon);
        Assert.Equal(_l["PlayerPlay"], vm.PlayDescription);
        Assert.Equal(1, _player.Pauses);

        vm.TogglePlay();
        Assert.True(vm.IsPlaying);
        Assert.Equal(2, _player.Plays);
    }

    [Fact]
    public void Siguiente_y_anterior_dentro_de_la_carpeta()
    {
        var vm = Vm();
        vm.Start();

        Assert.False(vm.Previous()); // la primera, al principio
        Assert.True(vm.Next());
        Assert.True(vm.Next());
        Assert.Equal("c.mp3", vm.Title);
        Assert.False(vm.Next());
        Assert.False(vm.HasNext);

        Assert.True(vm.Previous());
        Assert.Equal("b.mp3", vm.Title);
        Assert.Equal(new[] { "a.mp3", "b.mp3", "c.mp3", "b.mp3" }, _player.Opened.Select(Path.GetFileName));
    }

    [Fact]
    public void Anterior_con_la_cancion_empezada_vuelve_a_su_principio()
    {
        var vm = Vm(index: 1);
        vm.Start();
        _player.Position = TimeSpan.FromSeconds(30);
        vm.Tick();

        Assert.True(vm.Previous());

        Assert.Equal("b.mp3", vm.Title);
        Assert.Equal(TimeSpan.Zero, _player.Seeks.Single());
        Assert.Equal(TimeSpan.Zero, vm.Position);
    }

    [Fact]
    public void El_reloj_mueve_la_barra_salvo_mientras_se_arrastra()
    {
        var vm = Vm();
        vm.Tick(); // sin cargar: nada
        vm.Start();
        var changes = 0;
        vm.Changed += (_, _) => changes++;

        vm.Tick(); // nada ha cambiado
        Assert.Equal(0, changes);

        _player.Position = TimeSpan.FromSeconds(65);
        vm.Tick();
        Assert.Equal("1:05", vm.PositionText);
        Assert.Equal(65, vm.PositionSeconds);
        Assert.Equal(1, changes);

        vm.BeginSeek();
        Assert.True(vm.Seeking);
        _player.Position = TimeSpan.FromSeconds(70);
        vm.Tick();
        Assert.Equal(65, vm.PositionSeconds);

        vm.SeekPreview(120);
        Assert.Equal("2:00", vm.PositionText);
        Assert.Empty(_player.Seeks); // aun no salta

        vm.EndSeek(500); // pasado el final: al final
        Assert.False(vm.Seeking);
        Assert.Equal(TimeSpan.FromMinutes(3), _player.Seeks.Single());

        vm.SeekPreview(10); // sin arrastrar no hace nada
        Assert.Equal(180, vm.PositionSeconds);
    }

    [Fact]
    public void Saltar_sin_cargar_no_hace_nada()
    {
        var vm = Vm();
        vm.EndSeek(30);
        Assert.Empty(_player.Seeks);
    }

    [Fact]
    public void La_musica_sigue_con_la_siguiente_y_al_final_se_para()
    {
        var vm = Vm(index: 1);
        vm.Start();

        _player.RaiseCompleted();
        Assert.Equal("c.mp3", vm.Title);
        Assert.True(vm.IsPlaying);

        _player.RaiseCompleted();
        Assert.Equal("c.mp3", vm.Title);
        Assert.False(vm.IsPlaying);
        Assert.Equal(vm.Duration, vm.Position);

        // Reproducir al final vuelve a empezar.
        vm.TogglePlay();
        Assert.Equal(TimeSpan.Zero, _player.Seeks.Single());
        Assert.True(vm.IsPlaying);
    }

    [Fact]
    public void Con_el_ajuste_de_parar_la_musica_no_pasa_a_la_siguiente()
    {
        var continueAfterSong = false;
        var vm = new PlayerViewModel(Songs("a.mp3", "b.mp3"), 0, MediaKind.Audio, _player, _l, _dialogs, _actions,
            NullLogger.Instance, continueAfterSong: () => continueAfterSong);
        vm.Start();

        _player.RaiseCompleted();
        Assert.Equal("a.mp3", vm.Title);
        Assert.False(vm.IsPlaying);
        Assert.Equal(vm.Duration, vm.Position);

        // El ajuste se mira al terminar cada cancion: cambiado, vale desde la siguiente.
        continueAfterSong = true;
        vm.TogglePlay();
        _player.RaiseCompleted();
        Assert.Equal("b.mp3", vm.Title);
        Assert.True(vm.IsPlaying);
    }

    [Fact]
    public async Task Si_el_formato_no_se_puede_descodificar_lo_dice()
    {
        _player.FailOnOpen = true;
        _player.UnsupportedFormat = "AV1";
        _dialogs.Answer(true);
        var vm = Vm(MediaKind.Video, 0, "clip.mp4");

        vm.Start();
        await Task.Yield();

        Assert.Equal(string.Format(_l["PlayerUnsupportedCodec"], "clip.mp4", "AV1"), _dialogs.Last.Message);
        Assert.Equal("/sdcard/Musica/clip.mp4", _actions.Opened.Single());
    }

    [Fact]
    public void El_video_se_queda_al_final()
    {
        var vm = Vm(MediaKind.Video, 0, "a.mp4", "b.mp4");
        vm.Start();

        _player.RaiseCompleted();

        Assert.Equal("a.mp4", vm.Title);
        Assert.False(vm.IsPlaying);
    }

    [Theory]
    [InlineData(1920, 1080, ScreenOrientation.Landscape)]
    [InlineData(1080, 1920, ScreenOrientation.Portrait)]
    public void El_video_pide_girar_la_pantalla_segun_sus_medidas(int width, int height, ScreenOrientation expected)
    {
        _player.Width = width;
        _player.Height = height;
        var vm = Vm(MediaKind.Video, 0, "a.mp4");
        var wanted = new List<ScreenOrientation>();
        vm.OrientationWanted += (_, o) => wanted.Add(o);

        vm.Start();

        Assert.Equal(expected, wanted.Single());
    }

    [Fact]
    public void Sin_medidas_o_siendo_musica_no_gira_nada()
    {
        var wanted = 0;
        var video = Vm(MediaKind.Video, 0, "a.mp4");
        video.OrientationWanted += (_, _) => wanted++;
        video.Start();

        // Otro reproductor: el de arriba tambien escucha al compartido.
        var other = new FakeMediaPlayer { Width = 100, Height = 50 };
        var audio = new PlayerViewModel(Songs("a.mp3"), 0, MediaKind.Audio, other, _l, _dialogs, _actions, NullLogger.Instance);
        audio.OrientationWanted += (_, _) => wanted++;
        audio.Start();

        Assert.Equal(0, wanted);
    }

    [Fact]
    public async Task Si_no_se_puede_reproducir_ofrece_abrirlo_con_otra_app()
    {
        _player.FailOnOpen = true;
        _dialogs.Answer(true);
        var vm = Vm();
        var closed = 0;
        vm.CloseRequested += (_, _) => closed++;

        vm.Start();
        await Task.Yield();

        Assert.False(vm.IsReady);
        Assert.Contains("a.mp3", _dialogs.Last.Message);
        Assert.Equal("/sdcard/Musica/a.mp3", _actions.Opened.Single());
        Assert.Equal(0, closed);
    }

    [Fact]
    public async Task Si_no_se_puede_reproducir_y_no_se_abre_fuera_se_cierra()
    {
        _player.FailOnOpen = true;
        _dialogs.Answer(false);
        var vm = Vm();
        var closed = 0;
        vm.CloseRequested += (_, _) => closed++;

        vm.Start();
        await Task.Yield();

        Assert.Equal(1, closed);
        Assert.Empty(_actions.Opened);
    }

    [Fact]
    public async Task Abrir_con_otra_app_pausa_y_explica_los_fallos()
    {
        var vm = Vm();
        vm.Start();

        await vm.OpenWithAsync();
        Assert.False(vm.IsPlaying);
        Assert.Single(_actions.Opened);

        _actions.OpenResult = false;
        await vm.OpenWithAsync();
        Assert.Equal(_l["ErrorNoAppForFile"], _dialogs.Last.Message);

        _actions.OpenError = new InvalidOperationException("roto");
        await vm.OpenWithAsync();
        Assert.Contains("roto", _dialogs.Last.Message);
    }

    [Fact]
    public void En_segundo_plano_se_pausa_y_al_salir_se_suelta()
    {
        var vm = Vm();
        vm.Suspend(); // sin sonar: nada
        Assert.Equal(0, _player.Pauses);

        vm.Start();
        vm.Suspend();
        Assert.False(vm.IsPlaying);
        Assert.Equal(1, _player.Pauses);

        vm.Stop();
        vm.Stop(); // dos veces no hace nada
        Assert.Equal(1, _player.Disposals);

        // Lo que llegue despues de salir no hace nada.
        var changes = 0;
        vm.Changed += (_, _) => changes++;
        _player.RaisePrepared();
        _player.RaiseCompleted();
        _player.RaiseFailed();
        Assert.Equal(0, changes);
        Assert.DoesNotContain(_dialogs.Calls, c => c.Kind == "alert");
    }

    [Fact]
    public void Los_avisos_del_reproductor_pasan_por_el_hilo_de_la_interfaz()
    {
        var posted = 0;
        var vm = new PlayerViewModel(Songs("a.mp3"), 0, MediaKind.Audio, _player, _l, _dialogs, _actions, NullLogger.Instance,
            a => { posted++; a(); });

        vm.Start();

        Assert.Equal(1, posted);
        Assert.True(vm.IsPlaying);
    }

    [Fact]
    public void Si_no_debe_sonar_al_cargar_solo_se_prepara()
    {
        // Preparado tarde (despues de pausar a mano no hay nada que reproducir aun).
        _player.AutoPrepare = false;
        var vm = Vm();
        vm.Start();
        Assert.False(vm.IsReady);
        _player.RaisePrepared();
        Assert.True(vm.IsPlaying);
    }
}

/// <summary>La logica de la galeria sobre una carpeta temporal.</summary>
public sealed class GalleryViewModelTests : IDisposable
{
    private readonly TempFolder _tmp = new();
    private readonly RootedFileSystem _fs;
    private readonly MemorySettings _settings = new();
    private readonly LocalizationService _l;
    private readonly ScriptedDialogs _dialogs = new();
    private readonly FakeActions _actions = new();
    private readonly FakeToast _toast = new();

    public GalleryViewModelTests()
    {
        _fs = new RootedFileSystem(_tmp.Path);
        _l = new LocalizationService(_settings, NullLogger<LocalizationService>.Instance);
    }

    public void Dispose() => _tmp.Dispose();

    private GalleryViewModel Vm(int index = 0, params string[] names)
    {
        var items = names.Select(n => new FileItem { Name = n, FullPath = _tmp.File(n), Size = 3, Modified = DateTime.Now }).ToList();
        return new GalleryViewModel(items, index, _fs, _actions, _l, _dialogs, _toast, NullLogger.Instance);
    }

    [Fact]
    public void Sin_fotos_no_se_crea()
    {
        Assert.Throws<ArgumentException>(() => Vm());
    }

    [Fact]
    public void Pasa_de_foto_hasta_los_extremos()
    {
        var vm = Vm(1, "a.jpg", "b.jpg", "c.jpg");
        var changes = 0;
        vm.Changed += (_, _) => changes++;

        Assert.Equal("b.jpg", vm.Title);
        Assert.Equal("2 / 3", vm.Counter);
        Assert.True(vm.Next());
        Assert.False(vm.Next());
        Assert.False(vm.HasNext);
        Assert.True(vm.Previous());
        Assert.True(vm.Previous());
        Assert.False(vm.Previous());
        Assert.False(vm.HasPrevious);
        Assert.False(vm.Move(0));
        Assert.True(vm.Move(5)); // cualquier paso hacia delante es una foto
        Assert.Equal("b.jpg", vm.Current.Name);
        Assert.Equal(4, changes);
        Assert.Equal(3, vm.Items.Count);
    }

    [Fact]
    public async Task Compartir_y_abrir_con_otra_app()
    {
        var vm = Vm(0, "a.jpg");

        await vm.ShareAsync();
        Assert.Equal("a.jpg", _actions.Shared.Single().Title);

        await vm.OpenWithAsync();
        Assert.Equal(vm.Current.FullPath, _actions.Opened.Single());

        _actions.OpenResult = false;
        await vm.OpenWithAsync();
        Assert.Equal(_l["ErrorNoAppForFile"], _dialogs.Last.Message);

        _actions.OpenError = new InvalidOperationException("sin app");
        await vm.OpenWithAsync();
        Assert.Contains("sin app", _dialogs.Last.Message);

        _actions.ShareError = new InvalidOperationException("sin compartir");
        await vm.ShareAsync();
        Assert.Contains("sin compartir", _dialogs.Last.Message);
    }

    [Fact]
    public async Task Informacion_ensena_la_ficha_de_detalles()
    {
        var vm = Vm(0, "a.jpg");

        await vm.DetailsAsync();

        Assert.Equal(_l["Details"], _dialogs.Last.Title);
        Assert.Contains("a.jpg", _dialogs.Last.Message);
        Assert.Contains(vm.Current.FullPath, _dialogs.Last.Message);
    }

    [Fact]
    public async Task Borrar_pregunta_siempre_y_pasa_a_la_siguiente()
    {
        _settings.ConfirmDelete = false; // en la galeria se pregunta igual
        var vm = Vm(1, "a.jpg", "b.jpg", "c.jpg");

        _dialogs.Answer(false);
        await vm.DeleteAsync();
        Assert.True(File.Exists(vm.Current.FullPath));
        Assert.False(vm.Modified);

        _dialogs.Answer(true);
        await vm.DeleteAsync();
        Assert.False(File.Exists(_tmp.Combine("b.jpg")));
        Assert.True(vm.Modified);
        Assert.Equal("c.jpg", vm.Title);
        Assert.Equal("2 / 2", vm.Counter);
        Assert.Single(_toast.Shown);

        // Borrar la ultima ensena la anterior.
        _dialogs.Answer(true);
        await vm.DeleteAsync();
        Assert.Equal("a.jpg", vm.Title);
    }

    [Fact]
    public async Task Borrar_la_unica_cierra_la_galeria()
    {
        var vm = Vm(0, "a.jpg");
        var closed = 0;
        vm.CloseRequested += (_, _) => closed++;

        _dialogs.Answer(true);
        await vm.DeleteAsync();

        Assert.Equal(1, closed);
    }

    [Fact]
    public async Task Si_no_se_puede_borrar_lo_explica_y_se_queda()
    {
        var vm = Vm(0, "a.jpg", "b.jpg");
        _fs.DeleteErrorFor = vm.Current.FullPath;

        _dialogs.Answer(true);
        await vm.DeleteAsync();

        Assert.Equal(_l["Error"], _dialogs.Last.Title);
        Assert.Equal("a.jpg", vm.Title);
        Assert.False(vm.Modified);

        _fs.DeleteError = new IOException("bloqueado");
        _dialogs.Answer(true);
        await vm.DeleteAsync();
        Assert.Contains("bloqueado", _dialogs.Last.Message);
        Assert.False(vm.Modified);
    }
}

/// <summary>Lo comun de los reproductores de la plataforma, con uno de mentira por debajo.</summary>
public sealed class MediaPlayerBaseTests
{
    private sealed class CorePlayer : MediaPlayerBase
    {
        public List<string> Calls { get; } = new();
        public Exception? OpenError { get; set; }
        public bool Playing { get; set; }
        public int Ms { get; set; } = 1500;
        public int Length { get; set; } = 90_000;
        public Exception? Logged { get; private set; }

        protected override void OpenCore(string path)
        {
            Calls.Add("open " + path);
            if (OpenError is { } e)
                throw e;
        }

        protected override void PlayCore() { Calls.Add("play"); Playing = true; }
        protected override void PauseCore() { Calls.Add("pause"); Playing = false; }
        protected override void SeekCore(int milliseconds) => Calls.Add("seek " + milliseconds);
        protected override bool IsPlayingCore => Playing;
        protected override int PositionMsCore => Ms;
        protected override int DurationMsCore => Length;
        protected override void ReleaseCore() => Calls.Add("release");
        protected override void LogError(Exception? error) => Logged = error;

        public void Ready(int w = 0, int h = 0) => OnPrepared(w, h);
        public void Done() => OnCompleted();
        public void Broken() => OnError();
        public void Undecodable(string format) => OnError(null, format);
        public void Size(int w, int h, int rotation) => SetVideoSize(w, h, rotation);
    }

    [Fact]
    public void Si_falla_por_el_formato_lo_guarda_hasta_abrir_otro()
    {
        var p = new CorePlayer();
        var failed = 0;
        p.Failed += (_, _) => failed++;
        p.Open("/a.mp4");
        Assert.Null(p.UnsupportedFormat);

        p.Undecodable("AV1");
        Assert.Equal("AV1", p.UnsupportedFormat);
        Assert.Equal(1, failed);

        p.Open("/b.mp4");
        Assert.Null(p.UnsupportedFormat);
        p.Broken();
        Assert.Null(p.UnsupportedFormat);
    }

    [Fact]
    public void Hasta_estar_preparado_no_se_toca_nada()
    {
        var p = new CorePlayer();
        p.Open("/a.mp3");
        p.Play();
        p.Pause();
        p.SeekTo(TimeSpan.FromSeconds(5));

        Assert.Equal(new[] { "open /a.mp3" }, p.Calls);
        Assert.False(p.IsPlaying);
        Assert.Equal(TimeSpan.Zero, p.Position);
        Assert.Equal(TimeSpan.Zero, p.Duration);
    }

    [Fact]
    public void Preparado_reproduce_pausa_y_salta()
    {
        var p = new CorePlayer();
        var prepared = 0;
        p.Prepared += (_, _) => prepared++;
        p.Open("/a.mp3");
        p.Ready();

        p.Pause(); // no suena: nada
        p.Play();
        Assert.True(p.IsPlaying);
        p.Pause();
        p.SeekTo(TimeSpan.FromSeconds(2));
        p.SeekTo(TimeSpan.FromSeconds(-2));

        Assert.Equal(1, prepared);
        Assert.Equal(new[] { "open /a.mp3", "play", "pause", "seek 2000", "seek 0" }, p.Calls);
        Assert.Equal(TimeSpan.FromMilliseconds(1500), p.Position);
        Assert.Equal(TimeSpan.FromSeconds(90), p.Duration);

        p.Ms = -1;
        p.Length = -1; // un reproductor que aun no lo sabe
        Assert.Equal(TimeSpan.Zero, p.Position);
        Assert.Equal(TimeSpan.Zero, p.Duration);
    }

    [Theory]
    [InlineData(1920, 1080, 0, 1920, 1080)]
    [InlineData(1920, 1080, 90, 1080, 1920)]
    [InlineData(1920, 1080, 270, 1080, 1920)]
    [InlineData(1920, 1080, 180, 1920, 1080)]
    public void El_tamano_del_video_lleva_su_giro(int w, int h, int rotation, int expectedW, int expectedH)
    {
        var p = new CorePlayer();
        p.Size(w, h, rotation);
        p.Ready(640, 480); // ya se sabia: no lo cambia el reproductor

        Assert.Equal(expectedW, p.VideoWidth);
        Assert.Equal(expectedH, p.VideoHeight);

        p.Open("/b.mp4"); // otro fichero: se olvida
        Assert.Equal(0, p.VideoWidth);
        p.Ready(640, 480);
        Assert.Equal(640, p.VideoWidth);
        Assert.Equal(480, p.VideoHeight);
    }

    [Fact]
    public void Si_falla_suelta_y_avisa()
    {
        var p = new CorePlayer { OpenError = new IOException("roto") };
        var failed = 0;
        var completed = 0;
        p.Failed += (_, _) => failed++;
        p.Completed += (_, _) => completed++;

        p.Open("/a.mp3");
        Assert.Equal(1, failed);
        Assert.IsType<IOException>(p.Logged);
        Assert.Contains("release", p.Calls);

        p.OpenError = null;
        p.Open("/b.mp3");
        p.Ready();
        p.Done();
        p.Broken();
        Assert.Equal(1, completed);
        Assert.Equal(2, failed);
        Assert.False(p.IsPlaying);
    }

    [Fact]
    public void Soltado_ya_no_hace_nada()
    {
        var p = new CorePlayer();
        var events = 0;
        p.Prepared += (_, _) => events++;
        p.Completed += (_, _) => events++;
        p.Failed += (_, _) => events++;

        p.Dispose();
        p.Dispose();
        p.Open("/a.mp3");
        p.Ready();
        p.Done();
        p.Broken();

        Assert.Equal(0, events);
        Assert.Equal(new[] { "release" }, p.Calls);
    }

    [Fact]
    public void Sin_registro_propio_el_fallo_no_rompe()
    {
        var p = new SilentPlayer();
        p.Open("/a");
        Assert.True(p.Failed);
    }

    private sealed class SilentPlayer : MediaPlayerBase
    {
        public new bool Failed { get; private set; }
        public SilentPlayer() => base.Failed += (_, _) => Failed = true;
        protected override void OpenCore(string path) => throw new IOException();
        protected override void PlayCore() { }
        protected override void PauseCore() { }
        protected override void SeekCore(int milliseconds) { }
        protected override bool IsPlayingCore => false;
        protected override int PositionMsCore => 0;
        protected override int DurationMsCore => 0;
        protected override void ReleaseCore() { }
    }
}
