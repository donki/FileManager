using FileManager.Helpers;
using FileManager.Models;
using FileManager.Services;
using Microsoft.Extensions.Logging;

namespace FileManager.ViewModels;

/// <summary>
/// Logica del reproductor de musica y del de video: lista de la carpeta, reproducir y pausar, barra de
/// progreso con arrastre y anterior/siguiente. La pagina vuelca este estado (<see cref="Changed"/>),
/// llama a <see cref="Tick"/> con su reloj y le pasa los toques.
/// <para>No suena en segundo plano: al salir de la pantalla o de la app se para (<see cref="Stop"/>
/// y <see cref="Suspend"/>). Hacerlo bien pediria un servicio en primer plano con notificacion y su
/// declaracion en Play.</para>
/// </summary>
public sealed class PlayerViewModel
{
    /// <summary>«Anterior» con la cancion ya empezada vuelve a su principio, como en los reproductores.</summary>
    public static readonly TimeSpan RestartThreshold = TimeSpan.FromSeconds(3);

    private readonly List<FileItem> _items;
    private readonly IMediaPlayer _player;
    private readonly ILocalizationService _l;
    private readonly IDialogService _dialogs;
    private readonly IFileActionsService _actions;
    private readonly ILogger _logger;
    private readonly Action<Action> _post;
    private readonly Func<bool> _continueAfterSong;
    private bool _playWhenReady = true;
    private bool _stopped;

    public PlayerViewModel(IReadOnlyList<FileItem> items, int index, MediaKind kind, IMediaPlayer player,
        ILocalizationService localization, IDialogService dialogs, IFileActionsService actions, ILogger logger,
        Action<Action>? post = null, Func<bool>? continueAfterSong = null)
    {
        if (items.Count == 0)
            throw new ArgumentException("Nothing to play.", nameof(items));
        _items = items.ToList();
        Index = Math.Clamp(index, 0, _items.Count - 1);
        Kind = kind;
        _player = player;
        _l = localization;
        _dialogs = dialogs;
        _actions = actions;
        _logger = logger;
        _post = post ?? (a => a());
        // Se pregunta al terminar cada cancion: si se cambia el ajuste, vale desde la siguiente.
        _continueAfterSong = continueAfterSong ?? (() => true);

        _player.Prepared += (_, _) => _post(OnPrepared);
        _player.Completed += (_, _) => _post(OnCompleted);
        _player.Failed += (_, _) => _post(() => _ = OnFailedAsync());
    }

    public event EventHandler? Changed;

    /// <summary>La pagina debe cerrarse (el fichero no se puede reproducir y no se abre con otra app).</summary>
    public event EventHandler? CloseRequested;

    /// <summary>El video esta listo y pide esta orientacion de pantalla.</summary>
    public event EventHandler<ScreenOrientation>? OrientationWanted;

    public MediaKind Kind { get; }

    public IReadOnlyList<FileItem> Items => _items;

    public int Index { get; private set; }

    public FileItem Current => _items[Index];

    public string Title => Current.Name;

    public string Counter => $"{Index + 1} / {_items.Count}";

    public bool HasPrevious => Index > 0;

    public bool HasNext => Index < _items.Count - 1;

    public bool IsPlaying { get; private set; }

    /// <summary>Icono del boton grande: pausa mientras suena, reproducir si no.</summary>
    public string PlayIcon => IsPlaying ? "ic_pause_w.png" : "ic_play_w.png";

    /// <summary>Texto del boton grande para el lector de pantalla.</summary>
    public string PlayDescription => IsPlaying ? _l["PlayerPause"] : _l["PlayerPlay"];

    public bool IsReady { get; private set; }

    public TimeSpan Position { get; private set; }

    public TimeSpan Duration { get; private set; }

    /// <summary>Posicion en segundos para la barra (su maximo es <see cref="DurationSeconds"/>).</summary>
    public double PositionSeconds => Position.TotalSeconds;

    /// <summary>Nunca 0: la barra de progreso no admite un maximo igual a su minimo.</summary>
    public double DurationSeconds => Math.Max(1, Duration.TotalSeconds);

    public string PositionText => MediaTypes.FormatTime(Position);

    public string DurationText => MediaTypes.FormatTime(Duration);

    /// <summary>El usuario arrastra la barra: el reloj no la mueve mientras tanto.</summary>
    public bool Seeking { get; private set; }

    private void Notify() => Changed?.Invoke(this, EventArgs.Empty);

    /// <summary>Al aparecer la pantalla: carga y reproduce el fichero elegido.</summary>
    public void Start()
    {
        _stopped = false;
        Load(play: true);
    }

    private void Load(bool play)
    {
        IsReady = false;
        IsPlaying = false;
        Position = Duration = TimeSpan.Zero;
        _playWhenReady = play;
        Notify();
        _player.Open(Current.FullPath);
    }

    private void OnPrepared()
    {
        if (_stopped)
            return;
        IsReady = true;
        Duration = _player.Duration;
        Position = TimeSpan.Zero;
        if (Kind == MediaKind.Video && _player.VideoWidth > 0 && _player.VideoHeight > 0)
            OrientationWanted?.Invoke(this, _player.VideoWidth > _player.VideoHeight ? ScreenOrientation.Landscape : ScreenOrientation.Portrait);
        if (_playWhenReady)
        {
            _player.Play();
            IsPlaying = true;
        }
        Notify();
    }

    private void OnCompleted()
    {
        if (_stopped)
            return;
        // La musica sigue con la siguiente de la carpeta (salvo que el ajuste diga parar); el video
        // se queda al final.
        if (Kind == MediaKind.Audio && HasNext && _continueAfterSong())
        {
            Index++;
            Load(play: true);
            return;
        }

        IsPlaying = false;
        Position = Duration;
        Notify();
    }

    private async Task OnFailedAsync()
    {
        if (_stopped)
            return;
        IsReady = false;
        IsPlaying = false;
        Notify();
        _logger.LogWarning("Could not play {Path}", Current.FullPath);

        // Si es el formato (p. ej. un video AV1 en un movil sin descodificador), se dice cual.
        var format = _player.UnsupportedFormat;
        var message = format is null
            ? string.Format(_l.CurrentCulture, _l["PlayerCannotPlay"], Current.Name)
            : string.Format(_l.CurrentCulture, _l["PlayerUnsupportedCodec"], Current.Name, format);
        if (await _dialogs.AlertAsync(_l["Error"], message, _l["OpenWith"], _l["Close"]))
            await OpenWithAsync();
        else if (!IsReady)
            CloseRequested?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Boton grande: reproduce o pausa. Al final del video, vuelve a empezar.</summary>
    public void TogglePlay()
    {
        if (!IsReady)
            return;

        if (IsPlaying)
        {
            _player.Pause();
            IsPlaying = false;
        }
        else
        {
            if (Duration > TimeSpan.Zero && Position >= Duration)
            {
                _player.SeekTo(TimeSpan.Zero);
                Position = TimeSpan.Zero;
            }
            _player.Play();
            IsPlaying = true;
        }
        Notify();
    }

    /// <summary>Pasa a la siguiente de la carpeta. False si ya es la ultima.</summary>
    public bool Next()
    {
        if (!HasNext)
            return false;
        Index++;
        Load(play: true);
        return true;
    }

    /// <summary>
    /// Ya empezada, vuelve a su principio; al principio, pasa a la anterior. False si no ha hecho nada
    /// (la primera y al principio).
    /// </summary>
    public bool Previous()
    {
        if (IsReady && Position > RestartThreshold)
        {
            _player.SeekTo(TimeSpan.Zero);
            Position = TimeSpan.Zero;
            Notify();
            return true;
        }

        if (!HasPrevious)
            return false;
        Index--;
        Load(play: true);
        return true;
    }

    /// <summary>Reloj de la pagina (cuatro veces por segundo): posicion y estado.</summary>
    public void Tick()
    {
        if (!IsReady || Seeking)
            return;
        var position = _player.Position;
        var playing = _player.IsPlaying;
        if (position == Position && playing == IsPlaying)
            return;
        Position = position;
        IsPlaying = playing;
        Notify();
    }

    public void BeginSeek() => Seeking = true;

    /// <summary>La barra se mueve: mientras se arrastra solo cambia el tiempo que se ve.</summary>
    public void SeekPreview(double seconds)
    {
        if (!Seeking)
            return;
        Position = Clamp(seconds);
        Notify();
    }

    /// <summary>Suelta la barra (o un toque en ella): salta a esa posicion.</summary>
    public void EndSeek(double seconds)
    {
        Seeking = false;
        if (!IsReady)
            return;
        Position = Clamp(seconds);
        _player.SeekTo(Position);
        Notify();
    }

    private TimeSpan Clamp(double seconds) =>
        TimeSpan.FromSeconds(Math.Clamp(seconds, 0, Math.Max(0, Duration.TotalSeconds)));

    /// <summary>Abre el fichero con otra app (pausando el de aqui).</summary>
    public async Task OpenWithAsync()
    {
        if (IsPlaying)
            TogglePlay();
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

    /// <summary>La app pasa a segundo plano: se pausa (no suena con la pantalla apagada ni desde fuera).</summary>
    public void Suspend()
    {
        if (!IsPlaying)
            return;
        _player.Pause();
        IsPlaying = false;
        Notify();
    }

    /// <summary>Se sale del reproductor: se para y se suelta.</summary>
    public void Stop()
    {
        if (_stopped)
            return;
        _stopped = true;
        IsPlaying = false;
        try
        {
            _player.Pause();
        }
        finally
        {
            _player.Dispose();
        }
    }
}
