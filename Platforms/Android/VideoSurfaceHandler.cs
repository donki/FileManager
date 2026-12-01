using Android.Media;
using Android.Views;
using Android.Widget;
using FileManager.Controls;
using FileManager.Services;
using Microsoft.Maui.Handlers;

namespace FileManager.Platforms.Android;

/// <summary>
/// Pone un <c>VideoView</c> del sistema dentro de un marco negro: centrado y sin estirarse (el
/// <c>VideoView</c> se mide con la proporcion del video), y le da a <see cref="VideoSurface"/> su
/// reproductor.
/// </summary>
public sealed class VideoSurfaceHandler() : ViewHandler<VideoSurface, FrameLayout>(ViewMapper)
{
    protected override FrameLayout CreatePlatformView()
    {
        var frame = new FrameLayout(Context);
        frame.SetBackgroundColor(global::Android.Graphics.Color.Black);
        frame.AddView(new VideoView(Context),
            new FrameLayout.LayoutParams(ViewGroup.LayoutParams.WrapContent, ViewGroup.LayoutParams.WrapContent, GravityFlags.Center));
        return frame;
    }

    protected override void ConnectHandler(FrameLayout platformView)
    {
        base.ConnectHandler(platformView);
        if (platformView.GetChildAt(0) is VideoView video)
            VirtualView.Engine = new VideoViewPlayer(video);
    }

    protected override void DisconnectHandler(FrameLayout platformView)
    {
        // VideoSurface.Dispose suelta el reproductor y deja de escucharlo.
        VirtualView.Dispose();
        base.DisconnectHandler(platformView);
    }
}

/// <summary>El reproductor de un <c>VideoView</c>.</summary>
internal sealed class VideoViewPlayer : MediaPlayerBase
{
    private VideoView? _video;

    public VideoViewPlayer(VideoView video)
    {
        _video = video;
        var listener = new PlayerListener(mp => OnPrepared(mp?.VideoWidth ?? 0, mp?.VideoHeight ?? 0), _ => OnCompleted(), _ => OnError());
        video.SetOnPreparedListener(listener);
        video.SetOnCompletionListener(listener);
        video.SetOnErrorListener(listener);
    }

    protected override void OpenCore(string path)
    {
        // El tamano con su giro, del propio fichero; si no se puede leer, vale el del reproductor.
        try
        {
            using var retriever = new MediaMetadataRetriever();
            retriever.SetDataSource(path);
            SetVideoSize(Number(retriever, MetadataKey.VideoWidth), Number(retriever, MetadataKey.VideoHeight), Number(retriever, MetadataKey.VideoRotation));
        }
        catch (Exception)
        {
            // Sin medidas no se gira la pantalla; el video se ve igual.
        }
        _video?.SetVideoPath(path);
    }

    private static int Number(MediaMetadataRetriever retriever, MetadataKey key) =>
        int.TryParse(retriever.ExtractMetadata(key), out var value) ? value : 0;

    protected override void PlayCore() => _video?.Start();

    protected override void PauseCore() => _video?.Pause();

    protected override void SeekCore(int milliseconds) => _video?.SeekTo(milliseconds);

    protected override bool IsPlayingCore => _video?.IsPlaying == true;

    protected override int PositionMsCore => _video?.CurrentPosition ?? 0;

    protected override int DurationMsCore => _video?.Duration ?? 0;

    // Al fallar el VideoView se queda (puede abrir otro fichero); al salir se para y se suelta.
    protected override void ReleaseCore() => _video?.StopPlayback();
}
