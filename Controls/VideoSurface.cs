using FileManager.Services;

namespace FileManager.Controls;

/// <summary>
/// Donde se ve el video. En Android su handler pone un <c>PlayerView</c> de Media3 (que ya respeta el
/// giro y la proporcion del video) y le da a este control el reproductor ExoPlayer (<see cref="Engine"/>); el control lo
/// ofrece como <see cref="IMediaPlayer"/> a la logica del reproductor. Lo que se pide antes de que
/// haya handler (abrir el fichero) se guarda y se hace al conectarse.
/// </summary>
public sealed class VideoSurface : View, IMediaPlayer
{
    private IMediaPlayer? _engine;
    private string? _pendingPath;

    public event EventHandler? Prepared;
    public event EventHandler? Completed;
    public event EventHandler? Failed;

    /// <summary>El reproductor de la plataforma; lo pone el handler al conectarse y lo quita al soltarse.</summary>
    public IMediaPlayer? Engine
    {
        get => _engine;
        set
        {
            if (ReferenceEquals(_engine, value))
                return;
            if (_engine is not null)
            {
                _engine.Prepared -= OnPrepared;
                _engine.Completed -= OnCompleted;
                _engine.Failed -= OnFailed;
            }
            _engine = value;
            if (_engine is null)
                return;
            _engine.Prepared += OnPrepared;
            _engine.Completed += OnCompleted;
            _engine.Failed += OnFailed;
            if (_pendingPath is { } path)
            {
                _pendingPath = null;
                _engine.Open(path);
            }
        }
    }

    private void OnPrepared(object? sender, EventArgs e) => Prepared?.Invoke(this, e);

    private void OnCompleted(object? sender, EventArgs e) => Completed?.Invoke(this, e);

    private void OnFailed(object? sender, EventArgs e) => Failed?.Invoke(this, e);

    public void Open(string path)
    {
        if (_engine is null)
            _pendingPath = path;
        else
            _engine.Open(path);
    }

    public void Play() => _engine?.Play();

    public void Pause() => _engine?.Pause();

    public void SeekTo(TimeSpan position) => _engine?.SeekTo(position);

    public bool IsPlaying => _engine?.IsPlaying ?? false;

    public TimeSpan Position => _engine?.Position ?? TimeSpan.Zero;

    public TimeSpan Duration => _engine?.Duration ?? TimeSpan.Zero;

    public int VideoWidth => _engine?.VideoWidth ?? 0;

    public int VideoHeight => _engine?.VideoHeight ?? 0;

    public string? UnsupportedFormat => _engine?.UnsupportedFormat;

    /// <summary>Al salir del reproductor: suelta el de la plataforma.</summary>
    public void Dispose()
    {
        _pendingPath = null;
        var engine = _engine;
        Engine = null;
        engine?.Dispose();
    }
}
