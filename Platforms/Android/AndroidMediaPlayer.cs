using Android.Media;
using FileManager.Services;
using Microsoft.Extensions.Logging;
using AMediaPlayer = Android.Media.MediaPlayer;

namespace FileManager.Platforms.Android;

/// <summary>
/// Musica con el <c>MediaPlayer</c> del sistema (sin bibliotecas de fuera), preparada en segundo plano.
/// Solo suena con la app delante: no hay servicio en primer plano ni notificacion.
/// </summary>
public sealed class AndroidMediaPlayer(ILogger<AndroidMediaPlayer> logger) : MediaPlayerBase
{
    private AMediaPlayer? _player;

    protected override void OpenCore(string path)
    {
        ReleaseCore();
        var player = new AMediaPlayer();
        _player = player;
        using var attributes = new AudioAttributes.Builder()
            .SetUsage(AudioUsageKind.Media)!
            .SetContentType(AudioContentType.Music)!
            .Build();
        player.SetAudioAttributes(attributes!);
        // El oyente compara con el reproductor actual: los avisos de uno ya soltado no cuentan.
        var listener = new PlayerListener(
            mp => { if (ReferenceEquals(mp, _player)) OnPrepared(); },
            mp => { if (ReferenceEquals(mp, _player)) OnCompleted(); },
            mp => { if (ReferenceEquals(mp, _player)) OnError(); });
        player.SetOnPreparedListener(listener);
        player.SetOnCompletionListener(listener);
        player.SetOnErrorListener(listener);
        player.SetDataSource(path);
        player.PrepareAsync();
    }

    protected override void PlayCore() => _player?.Start();

    protected override void PauseCore() => _player?.Pause();

    protected override void SeekCore(int milliseconds) => _player?.SeekTo(milliseconds);

    protected override bool IsPlayingCore => _player?.IsPlaying == true;

    protected override int PositionMsCore => _player?.CurrentPosition ?? 0;

    protected override int DurationMsCore => _player?.Duration ?? 0;

    protected override void ReleaseCore()
    {
        var player = _player;
        _player = null;
        if (player is null)
            return;
        try
        {
            player.Reset();
            player.Release();
        }
        catch (Exception ex)
        {
            logger.LogDebug(ex, "Releasing the player");
        }
        player.Dispose();
    }

    protected override void LogError(Exception? error) => logger.LogWarning(error, "Could not play the file");
}

/// <summary>Los avisos de un <c>MediaPlayer</c> (o del de un <c>VideoView</c>) como acciones.</summary>
internal sealed class PlayerListener(Action<AMediaPlayer?> prepared, Action<AMediaPlayer?> completed, Action<AMediaPlayer?> failed)
    : Java.Lang.Object, AMediaPlayer.IOnPreparedListener, AMediaPlayer.IOnCompletionListener, AMediaPlayer.IOnErrorListener
{
    public void OnPrepared(AMediaPlayer? mp) => prepared(mp);

    public void OnCompletion(AMediaPlayer? mp) => completed(mp);

    // True: el sistema no saca su propio dialogo; lo explica la app con «Abrir con».
    public bool OnError(AMediaPlayer? mp, MediaError what, int extra)
    {
        failed(mp);
        return true;
    }
}
