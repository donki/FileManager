namespace FileManager.Services;

/// <summary>
/// Lo comun de los reproductores de la plataforma (ExoPlayer, para musica y video): nada se toca hasta que el fichero esta preparado, los avisos y el tamano del
/// video ya girado. Las clases de Android solo hacen las llamadas al sistema (los metodos
/// <c>...Core</c>) y avisan con <see cref="OnPrepared"/>, <see cref="OnCompleted"/> y
/// <see cref="OnError"/>.
/// </summary>
public abstract class MediaPlayerBase : IMediaPlayer
{
    private bool _disposed;

    public event EventHandler? Prepared;
    public event EventHandler? Completed;
    public event EventHandler? Failed;

    /// <summary>El fichero esta listo: ya se puede reproducir, mover y preguntar.</summary>
    protected bool IsPrepared { get; private set; }

    public int VideoWidth { get; private set; }

    public int VideoHeight { get; private set; }

    public string? UnsupportedFormat { get; private set; }

    public void Open(string path)
    {
        if (_disposed)
            return;
        IsPrepared = false;
        VideoWidth = VideoHeight = 0;
        UnsupportedFormat = null;
        try
        {
            OpenCore(path);
        }
        catch (Exception ex)
        {
            OnError(ex);
        }
    }

    public void Play()
    {
        if (IsPrepared)
            PlayCore();
    }

    public void Pause()
    {
        if (IsPrepared && IsPlayingCore)
            PauseCore();
    }

    public void SeekTo(TimeSpan position)
    {
        if (IsPrepared)
            SeekCore((int)Math.Max(0, position.TotalMilliseconds));
    }

    public bool IsPlaying => IsPrepared && IsPlayingCore;

    public TimeSpan Position => IsPrepared ? TimeSpan.FromMilliseconds(Math.Max(0, PositionMsCore)) : TimeSpan.Zero;

    public TimeSpan Duration => IsPrepared ? TimeSpan.FromMilliseconds(Math.Max(0, DurationMsCore)) : TimeSpan.Zero;

    /// <summary>
    /// Tamano del video como se debe ver: los moviles graban en vertical guardando la imagen tumbada y
    /// apuntando 90 o 270 grados.
    /// </summary>
    protected void SetVideoSize(int width, int height, int rotation)
    {
        (VideoWidth, VideoHeight) = rotation is 90 or 270 or -90 ? (height, width) : (width, height);
    }

    /// <summary>Preparado. Si aun no se sabia su tamano, vale el que da el reproductor.</summary>
    protected void OnPrepared(int width = 0, int height = 0)
    {
        if (_disposed)
            return;
        IsPrepared = true;
        if (VideoWidth <= 0 || VideoHeight <= 0)
            SetVideoSize(width, height, 0);
        Prepared?.Invoke(this, EventArgs.Empty);
    }

    protected void OnCompleted()
    {
        if (!_disposed)
            Completed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// No se puede reproducir: se suelta lo que hubiera y se avisa. <paramref name="unsupportedFormat"/>,
    /// si es porque el dispositivo no sabe descodificar ese formato.
    /// </summary>
    protected void OnError(Exception? error = null, string? unsupportedFormat = null)
    {
        if (_disposed)
            return;
        IsPrepared = false;
        UnsupportedFormat = unsupportedFormat;
        LogError(error);
        ReleaseCore();
        Failed?.Invoke(this, EventArgs.Empty);
    }

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;
        IsPrepared = false;
        ReleaseCore();
        GC.SuppressFinalize(this);
    }

    protected abstract void OpenCore(string path);

    protected abstract void PlayCore();

    protected abstract void PauseCore();

    protected abstract void SeekCore(int milliseconds);

    protected abstract bool IsPlayingCore { get; }

    protected abstract int PositionMsCore { get; }

    protected abstract int DurationMsCore { get; }

    /// <summary>Suelta el reproductor del sistema (al fallar y al salir). Puede llamarse sin nada que soltar.</summary>
    protected abstract void ReleaseCore();

    protected virtual void LogError(Exception? error)
    {
    }
}
