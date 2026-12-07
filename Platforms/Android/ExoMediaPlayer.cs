using Android.Content;
using Android.OS;
using AndroidX.Media3.Common;
using AndroidX.Media3.ExoPlayer;
using AndroidX.Media3.UI;
using FileManager.Helpers;
using FileManager.Services;
using Microsoft.Extensions.Logging;

namespace FileManager.Platforms.Android;

/// <summary>
/// Musica y video con ExoPlayer (AndroidX Media3, Apache 2.0). A diferencia del <c>MediaPlayer</c> del
/// sistema, lee MP4 fragmentado (el de los videos descargados de las webs de video), MKV/WebM, VP9,
/// AV1 y Opus, siempre que el dispositivo tenga descodificador para ese formato. Si no lo tiene, falla
/// diciendo cual (<see cref="IMediaPlayer.UnsupportedFormat"/>) para que la app lo explique y ofrezca
/// «Abrir con». Solo suena con la app delante: no hay servicio en primer plano ni notificacion.
/// </summary>
public sealed class ExoMediaPlayer : MediaPlayerBase
{
    // Player.STATE_* de Media3 (en el enlace de .NET solo salen dentro de BasePlayer.InterfaceConsts).
    private const int StateIdle = 1;
    private const int StateReady = 3;
    private const int StateEnded = 4;

    private readonly Context _context;
    private readonly bool _video;
    private readonly ILogger? _logger;
    private readonly Handler _main = new(Looper.MainLooper!);
    private IExoPlayer? _player;
    private bool _preparedSent;
    private PlayerView? _view;

    /// <summary>Para la musica (lo crea la inyeccion de dependencias).</summary>
    public ExoMediaPlayer(ILogger<ExoMediaPlayer> logger)
        : this(Platform.AppContext, video: false, logger)
    {
    }

    /// <summary>Para el video: ensena la imagen en <paramref name="view"/>.</summary>
    internal ExoMediaPlayer(Context context, bool video, ILogger? logger, PlayerView? view = null)
    {
        _context = context;
        _video = video;
        _logger = logger;
        _view = view;
    }

    protected override void OpenCore(string path)
    {
        var player = _player ??= Build();
        _preparedSent = false;
        player.Stop();
        player.ClearMediaItems();
        player.SetMediaItem(MediaItem.FromUri(global::Android.Net.Uri.FromFile(new Java.IO.File(path))!)!);
        player.PlayWhenReady = false;
        player.Prepare();
    }

    private IExoPlayer Build()
    {
        // Descodificadores en modo sincrono: con el asincrono algunos moviles dejaban una excepcion de
        // MediaCodec sin atender en un hilo del sistema (TDT Online, 2026.12.01.0). Y si el primer
        // descodificador no arranca, se prueba con el siguiente que haya (p. ej. el de software).
        var renderers = new DefaultRenderersFactory(_context)
            .ForceDisableMediaCodecAsynchronousQueueing()!
            .SetEnableDecoderFallback(true)!;
        var player = new ExoPlayerBuilder(_context, renderers).Build()!;
        var attributes = new AudioAttributes.Builder()
            .SetUsage(C.UsageMedia)!
            .SetContentType(_video ? C.AudioContentTypeMovie : C.AudioContentTypeMusic)!
            .Build()!;
        // True: se calla si otra app pide el audio (una llamada, otra musica).
        player.SetAudioAttributes(attributes, true);
        player.AddListener(new Listener(this, player));
        if (_view is not null)
            _view.Player = player;
        return player;
    }

    protected override void PlayCore() => _player?.Play();

    protected override void PauseCore() => _player?.Pause();

    protected override void SeekCore(int milliseconds) => _player?.SeekTo(milliseconds);

    // «Sonando» es que se ha pedido que suene y no ha terminado: mientras carga un trozo tambien,
    // para que el boton no parpadee.
    protected override bool IsPlayingCore =>
        _player is { } p && p.PlayWhenReady && p.PlaybackState is not (StateEnded or StateIdle);

    protected override int PositionMsCore => _player is { } p ? Clamp(p.CurrentPosition) : 0;

    protected override int DurationMsCore => _player is { } p && p.Duration != C.TimeUnset ? Clamp(p.Duration) : 0;

    private static int Clamp(long ms) => (int)Math.Clamp(ms, 0, int.MaxValue);

    protected override void ReleaseCore()
    {
        var player = _player;
        _player = null;
        if (player is null)
            return;
        try
        {
            if (_view is not null && ReferenceEquals(_view.Player, player))
                _view.Player = null;
            player.Release();
        }
        catch (Exception ex)
        {
            _logger?.LogDebug(ex, "Releasing the player");
        }
        player.Dispose();
    }

    protected override void LogError(Exception? error) => _logger?.LogWarning(error, "Could not play the file");

    /// <summary>Listo por primera vez: tamano del video (ya girado) y aviso.</summary>
    private void OnReady(IExoPlayer player)
    {
        if (_preparedSent)
            return;
        _preparedSent = true;
        if (_video)
        {
            var size = player.VideoSize;
            if (size is { Width: > 0, Height: > 0 })
                SetVideoSize(size.Width, size.Height, 0);
            else if (player.VideoFormat is { Width: > 0, Height: > 0 } format)
                SetVideoSize(format.Width, format.Height, format.RotationDegrees);
        }
        OnPrepared();
    }

    /// <summary>
    /// Las pistas ya se conocen: si la principal (la imagen en un video, el sonido en la musica) no
    /// tiene descodificador en este dispositivo, falla diciendo de que formato es. Sin esto ExoPlayer
    /// se la salta y reproduciria un video negro con solo el sonido.
    /// </summary>
    private void CheckTracks(Tracks tracks)
    {
        var type = _video ? C.TrackTypeVideo : C.TrackTypeAudio;
        if (!tracks.ContainsType(type) || tracks.IsTypeSupported(type, true))
            return;
        Fail(null, FormatOf(tracks, type));
    }

    private void OnPlayerError(IExoPlayer player, PlaybackException error)
    {
        // Los errores del descodificador son de formato: se dice cual era.
        string? format = null;
        if (error.ErrorCode is PlaybackException.ErrorCodeDecoderInitFailed
            or PlaybackException.ErrorCodeDecoderQueryFailed
            or PlaybackException.ErrorCodeDecodingFailed
            or PlaybackException.ErrorCodeDecodingFormatExceedsCapabilities
            or PlaybackException.ErrorCodeDecodingFormatUnsupported)
        {
            var mime = (_video ? player.VideoFormat : player.AudioFormat)?.SampleMimeType;
            format = MediaTypes.CodecName(mime)
                ?? FormatOf(player.CurrentTracks!, _video ? C.TrackTypeVideo : C.TrackTypeAudio);
        }
        Fail(error, format);
    }

    private static string? FormatOf(Tracks tracks, int type)
    {
        // Groups llega como lista de Java sin tipo (ImmutableList de Guava).
        foreach (var group in ((System.Collections.IEnumerable)tracks.Groups!).OfType<Tracks.Group>())
        {
            if (group.Type != type)
                continue;
            for (var i = 0; i < group.Length; i++)
            {
                if (MediaTypes.CodecName(group.GetTrackFormat(i)?.SampleMimeType) is { } name)
                    return name;
            }
        }
        return null;
    }

    /// <summary>Fuera de la llamada del oyente: soltar el reproductor desde dentro de su aviso no es seguro.</summary>
    private void Fail(Exception? error, string? format) =>
        _main.Post(() =>
        {
            if (_player is not null)
                OnError(error, format);
        });

    /// <summary>Los avisos de ExoPlayer; los de un reproductor ya soltado no cuentan.</summary>
    private sealed class Listener(ExoMediaPlayer owner, IExoPlayer player) : Java.Lang.Object, IPlayerListener
    {
        private bool Current => ReferenceEquals(owner._player, player);

        public void OnPlaybackStateChanged(int playbackState)
        {
            if (!Current)
                return;
            if (playbackState == StateReady)
                owner.OnReady(player);
            else if (playbackState == StateEnded && owner._preparedSent)
                owner.OnCompleted();
        }

        public void OnTracksChanged(Tracks? tracks)
        {
            if (Current && tracks is not null)
                owner.CheckTracks(tracks);
        }

        public void OnPlayerError(PlaybackException? error)
        {
            if (Current && error is not null)
                owner.OnPlayerError(player, error);
        }
    }
}
