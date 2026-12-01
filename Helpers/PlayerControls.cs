using FileManager.ViewModels;

namespace FileManager.Helpers;

/// <summary>
/// Lo comun de las pantallas de musica y de video: vuelca el estado de <see cref="PlayerViewModel"/>
/// en la barra de progreso, los tiempos y los botones, mueve la barra con un reloj y pasa los toques
/// a la logica. La barra se arrastra (salta al soltar) o se toca (salta en el acto).
/// </summary>
public sealed class PlayerControls
{
    /// <summary>Cada cuanto se mira la posicion.</summary>
    public static readonly TimeSpan TickInterval = TimeSpan.FromMilliseconds(250);

    private readonly PlayerViewModel _vm;
    private readonly Slider _slider;
    private readonly Label _position;
    private readonly Label _duration;
    private readonly ImageButton _play;
    private readonly ImageButton _previous;
    private readonly ImageButton _next;
    private readonly Func<string, string> _text;
    private readonly IDispatcherTimer _timer;
    private bool _rendering;

    public PlayerControls(PlayerViewModel vm, IDispatcher dispatcher, Slider slider, Label position, Label duration,
        ImageButton play, ImageButton previous, ImageButton next, Func<string, string> text)
    {
        _vm = vm;
        _slider = slider;
        _position = position;
        _duration = duration;
        _play = play;
        _previous = previous;
        _next = next;
        _text = text;

        _timer = dispatcher.CreateTimer();
        _timer.Interval = TickInterval;
        _timer.Tick += (_, _) => _vm.Tick();

        _slider.DragStarted += (_, _) => _vm.BeginSeek();
        _slider.DragCompleted += (_, _) => _vm.EndSeek(_slider.Value);
        _slider.ValueChanged += OnValueChanged;
        _play.Clicked += (_, _) => _vm.TogglePlay();
        _previous.Clicked += (_, _) => _vm.Previous();
        _next.Clicked += (_, _) => _vm.Next();
    }

    public bool TimerRunning => _timer.IsRunning;

    public void Start() => _timer.Start();

    public void Stop() => _timer.Stop();

    private void OnValueChanged(object? sender, ValueChangedEventArgs e)
    {
        if (_rendering)
            return;
        if (_vm.Seeking)
            _vm.SeekPreview(e.NewValue);
        else
            _vm.EndSeek(e.NewValue); // un toque en la barra, sin arrastrar
    }

    /// <summary>Vuelca el estado de la logica en los controles.</summary>
    public void Render()
    {
        _rendering = true;
        try
        {
            _slider.Maximum = _vm.DurationSeconds;
            if (!_vm.Seeking || _slider.Value != _vm.PositionSeconds)
                _slider.Value = Math.Min(_vm.PositionSeconds, _slider.Maximum);
            _slider.IsEnabled = _vm.IsReady;
        }
        finally
        {
            _rendering = false;
        }

        _position.Text = _vm.PositionText;
        _duration.Text = _vm.DurationText;
        _play.Source = _vm.PlayIcon;
        SemanticProperties.SetDescription(_play, _vm.PlayDescription);
        SemanticProperties.SetDescription(_previous, _text("ViewerPrevious"));
        SemanticProperties.SetDescription(_next, _text("ViewerNext"));
        // Sin anterior ni siguiente en la carpeta, el boton se atenua (anterior sigue sirviendo para
        // volver al principio de la que suena).
        _previous.Opacity = _vm.HasPrevious || _vm.Position > PlayerViewModel.RestartThreshold ? 1 : 0.4;
        _next.Opacity = _vm.HasNext ? 1 : 0.4;
    }
}
