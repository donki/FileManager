using Android.Views;
using AndroidX.Core.View;
using FileManager.Services;

namespace FileManager.Platforms.Android;

/// <summary>Pantalla completa, orientacion y pantalla encendida sobre la actividad de la app.</summary>
public sealed class ScreenService : IScreenService
{
    private static global::Android.App.Activity? Activity => Platform.CurrentActivity;

    public void SetFullScreen(bool fullScreen)
    {
        var window = Activity?.Window;
        if (window is null)
            return;
        var controller = WindowCompat.GetInsetsController(window, window.DecorView);
        if (controller is null)
            return;
        if (fullScreen)
        {
            // Las barras vuelven un momento al deslizar desde el borde.
            controller.SystemBarsBehavior = WindowInsetsControllerCompat.BehaviorShowTransientBarsBySwipe;
            controller.Hide(WindowInsetsCompat.Type.SystemBars());
        }
        else
        {
            controller.Show(WindowInsetsCompat.Type.SystemBars());
        }
    }

    public void SetOrientation(ScreenOrientation orientation)
    {
        if (Activity is not { } activity)
            return;
        activity.RequestedOrientation = orientation switch
        {
            ScreenOrientation.Landscape => global::Android.Content.PM.ScreenOrientation.SensorLandscape,
            ScreenOrientation.Portrait => global::Android.Content.PM.ScreenOrientation.SensorPortrait,
            _ => global::Android.Content.PM.ScreenOrientation.Unspecified,
        };
    }

    public void KeepScreenOn(bool on)
    {
        var window = Activity?.Window;
        if (window is null)
            return;
        if (on)
            window.AddFlags(WindowManagerFlags.KeepScreenOn);
        else
            window.ClearFlags(WindowManagerFlags.KeepScreenOn);
    }
}
