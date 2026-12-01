namespace FileManager.Helpers;

/// <summary>
/// Ampliacion y desplazamiento de la foto en la galeria: pellizcar, doble toque y arrastrar, con los
/// topes para que la foto no se salga de la pantalla. Sin interfaz, para poder probarlo.
/// </summary>
public sealed class ZoomState
{
    public const double MinScale = 1;
    public const double MaxScale = 5;

    /// <summary>A cuanto amplia el doble toque.</summary>
    public const double DoubleTapScale = 2.5;

    /// <summary>Que parte del ancho hay que arrastrar sin ampliar para pasar de foto.</summary>
    public const double SwipeFraction = 0.18;

    private double _panStartX;
    private double _panStartY;

    public double Scale { get; private set; } = 1;

    public double TranslationX { get; private set; }

    public double TranslationY { get; private set; }

    /// <summary>Medidas de la vista (la pagina las pone al cambiar de tamano).</summary>
    public double Width { get; set; }

    public double Height { get; set; }

    public bool IsZoomed => Scale > MinScale + 0.01;

    /// <summary>Vuelve a la foto entera (al pasar a otra).</summary>
    public void Reset()
    {
        Scale = 1;
        TranslationX = TranslationY = 0;
    }

    /// <summary>
    /// Pellizco en curso: <paramref name="delta"/> es cuanto ha crecido desde el aviso anterior (asi lo
    /// da MAUI, no desde que empezo).
    /// </summary>
    public void PinchBy(double delta)
    {
        if (delta <= 0)
            return;
        Scale = Math.Clamp(Scale * delta, MinScale, MaxScale);
        Clamp();
    }

    /// <summary>Doble toque: amplia si esta entera y vuelve a entera si estaba ampliada.</summary>
    public void DoubleTap()
    {
        if (IsZoomed)
            Reset();
        else
            Scale = DoubleTapScale;
    }

    public void PanStarted()
    {
        _panStartX = TranslationX;
        _panStartY = TranslationY;
    }

    /// <summary>
    /// Arrastre en curso. Ampliada, mueve la foto; entera, la desliza solo de lado para que se vea que va
    /// a pasar a la siguiente.
    /// </summary>
    public void PanTo(double totalX, double totalY)
    {
        if (IsZoomed)
        {
            TranslationX = _panStartX + totalX;
            TranslationY = _panStartY + totalY;
            Clamp();
        }
        else
        {
            TranslationX = totalX;
            TranslationY = 0;
        }
    }

    /// <summary>
    /// Fin del arrastre: +1 pasa a la siguiente (arrastre hacia la izquierda), -1 a la anterior y 0 se
    /// queda. Ampliada nunca pasa; entera, si no llega al tope, la foto vuelve a su sitio.
    /// </summary>
    public int PanCompleted()
    {
        if (IsZoomed)
            return 0;

        var dx = TranslationX;
        TranslationX = 0;
        if (Width <= 0 || Math.Abs(dx) < Width * SwipeFraction)
            return 0;
        return dx < 0 ? 1 : -1;
    }

    // Ampliada, la foto puede moverse hasta que su borde llega al de la pantalla.
    private void Clamp()
    {
        var maxX = Math.Max(0, (Scale - 1) * Width / 2);
        var maxY = Math.Max(0, (Scale - 1) * Height / 2);
        TranslationX = Math.Clamp(TranslationX, -maxX, maxX);
        TranslationY = Math.Clamp(TranslationY, -maxY, maxY);
    }
}
