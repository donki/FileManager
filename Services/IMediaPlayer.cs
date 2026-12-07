namespace FileManager.Services;

/// <summary>
/// Reproductor de un fichero de audio o de video. En Android, ExoPlayer (Media3) para los dos: suelto
/// para la musica y dentro del control <see cref="Controls.VideoSurface"/> para los videos; en las
/// pruebas, uno de mentira. Los eventos pueden llegar desde otro hilo: quien escucha los pasa al de la
/// interfaz.
/// </summary>
public interface IMediaPlayer : IDisposable
{
    /// <summary>El fichero esta listo para sonar (ya se sabe su duracion y, si es video, su tamano).</summary>
    event EventHandler? Prepared;

    /// <summary>Ha llegado al final.</summary>
    event EventHandler? Completed;

    /// <summary>No se puede reproducir (formato no soportado o fichero roto).</summary>
    event EventHandler? Failed;

    /// <summary>Carga un fichero (para el que sonaba). Avisa con <see cref="Prepared"/> o <see cref="Failed"/>.</summary>
    void Open(string path);

    void Play();

    void Pause();

    void SeekTo(TimeSpan position);

    bool IsPlaying { get; }

    TimeSpan Position { get; }

    TimeSpan Duration { get; }

    /// <summary>Tamano del video ya girado como se debe ver (0 en el audio o si aun no se sabe).</summary>
    int VideoWidth { get; }

    int VideoHeight { get; }

    /// <summary>
    /// Si ha fallado porque el dispositivo no sabe descodificar el formato del fichero, su nombre
    /// (p. ej. «AV1» o «VP9»); null si no se sabe o si ha fallado por otra cosa.
    /// </summary>
    string? UnsupportedFormat { get; }
}

/// <summary>Sin plataforma que reproduzca (el banco de pruebas sin reproductor de mentira): nada suena.</summary>
public sealed class NoMediaPlayer : IMediaPlayer
{
    public event EventHandler? Prepared { add { } remove { } }
    public event EventHandler? Completed { add { } remove { } }
    public event EventHandler? Failed;

    public void Open(string path) => Failed?.Invoke(this, EventArgs.Empty);
    public void Play() { }
    public void Pause() { }
    public void SeekTo(TimeSpan position) { }
    public bool IsPlaying => false;
    public TimeSpan Position => TimeSpan.Zero;
    public TimeSpan Duration => TimeSpan.Zero;
    public int VideoWidth => 0;
    public int VideoHeight => 0;
    public string? UnsupportedFormat => null;
    public void Dispose() { }
}

/// <summary>Orientacion de la pantalla que pide un visor.</summary>
public enum ScreenOrientation
{
    /// <summary>La que diga el sensor y el ajuste del sistema (lo normal en la app).</summary>
    Any,
    Landscape,
    Portrait
}

/// <summary>Pantalla completa, orientacion y pantalla encendida para los visores.</summary>
public interface IScreenService
{
    /// <summary>Oculta (o vuelve a ensenar) las barras del sistema.</summary>
    void SetFullScreen(bool fullScreen);

    void SetOrientation(ScreenOrientation orientation);

    /// <summary>Que la pantalla no se apague mientras se ve un video.</summary>
    void KeepScreenOn(bool on);
}

/// <summary>Sin plataforma: no hace nada.</summary>
public sealed class NoScreenService : IScreenService
{
    public void SetFullScreen(bool fullScreen) { }
    public void SetOrientation(ScreenOrientation orientation) { }
    public void KeepScreenOn(bool on) { }
}
