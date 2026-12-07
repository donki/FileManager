namespace FileManager.Models;

/// <summary>
/// Por donde va un pegado (copiar o mover): bytes copiados de todos y el elemento que se esta
/// copiando. Mover dentro de la misma memoria no copia bytes: cuenta el elemento entero de golpe.
/// </summary>
public sealed record TransferProgress(long BytesDone, long BytesTotal, string CurrentName)
{
    /// <summary>De 0 a 1, para la barra de progreso.</summary>
    public double Fraction => BytesTotal <= 0 ? 0 : Math.Clamp((double)BytesDone / BytesTotal, 0, 1);
}
