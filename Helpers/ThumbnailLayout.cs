using FileManager.Models;

namespace FileManager.Helpers;

/// <summary>
/// Medidas de la columna del icono en la lista y en la franja de recientes segun el tamano de miniatura
/// elegido. La pagina las publica como recursos dinamicos (<see cref="Apply"/>), asi que un cambio en
/// Configuracion se ve en el acto en todas las filas, sin rehacer la lista.
/// <list type="bullet">
/// <item>La miniatura mide <see cref="Thumb"/>; las carpetas y los demas ficheros llevan su pastilla
/// redonda (<see cref="IconTile"/>), que crece un poco menos, centrada en el mismo hueco
/// (<see cref="Slot"/>) para que los nombres queden alineados.</item>
/// <item>Con las miniaturas apagadas el hueco es el de la pastilla.</item>
/// <item>Cuanto mas alta la fila, mas lineas caben para el nombre y los detalles.</item>
/// </list>
/// </summary>
public sealed record ThumbnailLayout(
    double Thumb,
    double Slot,
    double IconTile,
    double Glyph,
    double ThumbCorner,
    double Badge,
    double BadgeGlyph,
    int NameLines,
    int DetailLines)
{
    // Claves de los recursos que usan las plantillas de MainPage.xaml.
    public const string ThumbKey = "ThumbSize";
    public const string SlotKey = "ThumbSlot";
    public const string IconTileKey = "IconTileSize";
    public const string IconTileCornerKey = "IconTileCorner";
    public const string GlyphKey = "IconGlyphSize";
    public const string ThumbCornerKey = "ThumbCorner";
    public const string BadgeKey = "BadgeSize";
    public const string BadgeCornerKey = "BadgeCorner";
    public const string BadgeGlyphKey = "BadgeGlyphSize";
    public const string NameLinesKey = "NameMaxLines";
    public const string NameBreakKey = "NameBreakMode";
    public const string DetailLinesKey = "DetailMaxLines";

    public static ThumbnailLayout For(ThumbnailSize size, bool showThumbnails)
    {
        var layout = size switch
        {
            ThumbnailSize.Small => new ThumbnailLayout(44, 44, 44, 24, 12, 18, 12, 1, 1),
            ThumbnailSize.Large => new ThumbnailLayout(110, 110, 56, 30, 18, 28, 18, 2, 2),
            _ => new ThumbnailLayout(72, 72, 48, 26, 14, 22, 14, 2, 1),
        };
        return showThumbnails ? layout : layout with { Slot = layout.IconTile };
    }

    /// <summary>
    /// Con una sola linea el nombre se corta por el medio (se ve la extension); con mas, Android solo
    /// sabe cortar por el final.
    /// </summary>
    public LineBreakMode NameBreakMode => NameLines == 1 ? LineBreakMode.MiddleTruncation : LineBreakMode.TailTruncation;

    /// <summary>Publica las medidas en los recursos de la pagina.</summary>
    public void Apply(ResourceDictionary resources)
    {
        resources[ThumbKey] = Thumb;
        resources[SlotKey] = Slot;
        resources[IconTileKey] = IconTile;
        resources[IconTileCornerKey] = new CornerRadius(IconTile / 2);
        resources[GlyphKey] = Glyph;
        resources[ThumbCornerKey] = new CornerRadius(ThumbCorner);
        resources[BadgeKey] = Badge;
        resources[BadgeCornerKey] = new CornerRadius(Badge / 2);
        resources[BadgeGlyphKey] = BadgeGlyph;
        resources[NameLinesKey] = NameLines;
        resources[NameBreakKey] = NameBreakMode;
        resources[DetailLinesKey] = DetailLines;
    }
}
