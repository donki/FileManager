using FileManager.Helpers;
using FileManager.Pages;
using FileManager.Services;
using Microsoft.Extensions.Logging;

namespace FileManager;

public static class MauiProgram
{
    public static MauiApp CreateMauiApp()
    {
        // Gestor global de excepciones (General 6.12): un error inesperado se registra y se avisa en
        // el idioma elegido en la app (no toca la cultura), y la app sigue.
        SocShared.CrashGuard.Install("File Manager", language: () =>
            IPlatformApplication.Current?.Services.GetService<ILocalizationService>()?.CurrentLanguage);

        var builder = MauiApp.CreateBuilder();

        // Sin fuentes propias: se usa la del sistema, que ya cubre los idiomas soportados.
        builder.UseMauiApp<App>();
#if ANDROID
        // El video de los visores: un PlayerView de Media3 con ExoPlayer.
        builder.ConfigureMauiHandlers(handlers =>
            handlers.AddHandler<Controls.VideoSurface, Platforms.Android.VideoSurfaceHandler>());
#endif

#if DEBUG
        // Trazas de depuracion solo en Debug (constitucion 17).
        builder.Logging.AddDebug();
        builder.Logging.SetMinimumLevel(LogLevel.Debug);
#else
        builder.Logging.SetMinimumLevel(LogLevel.Warning);
#endif

        // Servicios (constitucion 4: inyeccion de dependencias para todos los servicios).
        builder.Services.AddSingleton<ISettingsService, SettingsService>();
        builder.Services.AddSingleton<ILocalizationService, LocalizationService>();
        builder.Services.AddSingleton<IFileSystemService, FileSystemService>();
        builder.Services.AddSingleton<IFileClipboardService, FileClipboardService>();
        builder.Services.AddSingleton<IFileActionsService, FileActionsService>();
        builder.Services.AddSingleton<IArchiveService, ArchiveService>();
        // El registro se perdio en el incidente de reorganizacion y la app abortaba al arrancar:
        // App.CreateWindow resuelve MainPage, que pide UpdateService por constructor.
        builder.Services.AddSingleton<IAppEnvironment, MauiAppEnvironment>();
        builder.Services.AddSingleton<UpdateService>();
        builder.Services.AddSingleton(sp => new ThumbnailService(
            sp.GetRequiredService<ISettingsService>(),
            sp.GetRequiredService<IThumbnailGenerator>(),
            Path.Combine(FileSystem.CacheDirectory, "thumbnails"),
            sp.GetRequiredService<ILogger<ThumbnailService>>()));
#if ANDROID
        builder.Services.AddSingleton<IThumbnailGenerator, Platforms.Android.ThumbnailGenerator>();
        builder.Services.AddSingleton<IStoragePermissionService, Platforms.Android.StoragePermissionService>();
        builder.Services.AddSingleton<IToastService, Platforms.Android.ToastService>();
        builder.Services.AddTransient<IMediaPlayer, Platforms.Android.ExoMediaPlayer>();
        builder.Services.AddSingleton<IScreenService, Platforms.Android.ScreenService>();
#else
        builder.Services.AddSingleton<IThumbnailGenerator, NoThumbnailGenerator>();
        builder.Services.AddTransient<IMediaPlayer, NoMediaPlayer>();
        builder.Services.AddSingleton<IScreenService, NoScreenService>();
#endif

        // Paginas (carpeta Pages): enlace fino con su logica en ViewModels (ver README, Arquitectura).
        builder.Services.AddSingleton<MainPage>();
        builder.Services.AddTransient<SettingsPage>();
        builder.Services.AddTransient<AboutPage>();

        var app = builder.Build();
        ServiceHelper.Initialize(app.Services);
        return app;
    }
}
