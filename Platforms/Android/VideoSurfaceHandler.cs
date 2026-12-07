using AndroidX.Media3.UI;
using FileManager.Controls;
using Microsoft.Extensions.Logging;
using Microsoft.Maui.Handlers;

namespace FileManager.Platforms.Android;

/// <summary>
/// Pone un <c>PlayerView</c> de Media3 (sin sus controles: los pone la pagina) sobre fondo negro, con
/// la imagen centrada y sin estirarse, y le da a <see cref="VideoSurface"/> su reproductor ExoPlayer.
/// </summary>
public sealed class VideoSurfaceHandler() : ViewHandler<VideoSurface, PlayerView>(ViewMapper)
{
    protected override PlayerView CreatePlatformView()
    {
        var view = new PlayerView(Context)
        {
            UseController = false,
            ResizeMode = AspectRatioFrameLayout.ResizeModeFit,
        };
        view.SetShutterBackgroundColor(global::Android.Graphics.Color.Black);
        view.SetBackgroundColor(global::Android.Graphics.Color.Black);
        return view;
    }

    protected override void ConnectHandler(PlayerView platformView)
    {
        base.ConnectHandler(platformView);
        var logger = MauiContext?.Services.GetService<ILogger<ExoMediaPlayer>>();
        VirtualView.Engine = new ExoMediaPlayer(Context, video: true, logger, platformView);
    }

    protected override void DisconnectHandler(PlayerView platformView)
    {
        // VideoSurface.Dispose suelta el reproductor y deja de escucharlo.
        VirtualView.Dispose();
        base.DisconnectHandler(platformView);
    }
}
