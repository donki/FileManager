using FileManager.Helpers;
using FileManager.Models;
using FileManager.Pages;
using FileManager.Services;
using FileManager.ViewModels;
using Microsoft.Extensions.Logging.Abstractions;

namespace FileManager.Tests;

/// <summary>Medidas de la columna del icono para cada tamano de miniatura.</summary>
public sealed class ThumbnailLayoutTests
{
    [Theory]
    [InlineData(ThumbnailSize.Small, 44, 44, 1, 1)]
    [InlineData(ThumbnailSize.Medium, 72, 48, 2, 1)]
    [InlineData(ThumbnailSize.Large, 110, 56, 2, 2)]
    public void Cada_tamano_tiene_sus_medidas(ThumbnailSize size, double thumb, double tile, int nameLines, int detailLines)
    {
        var layout = ThumbnailLayout.For(size, showThumbnails: true);

        Assert.Equal(thumb, layout.Thumb);
        Assert.Equal(thumb, layout.Slot);
        Assert.Equal(tile, layout.IconTile);
        Assert.Equal(nameLines, layout.NameLines);
        Assert.Equal(detailLines, layout.DetailLines);
        // La pastilla del icono nunca pasa de la miniatura y su dibujo cabe dentro con margen.
        Assert.True(layout.IconTile <= layout.Thumb);
        Assert.True(layout.Glyph < layout.IconTile);
        Assert.True(layout.Badge < layout.Thumb / 2);
        Assert.True(layout.BadgeGlyph < layout.Badge);
    }

    [Fact]
    public void Crecen_con_el_tamano()
    {
        var small = ThumbnailLayout.For(ThumbnailSize.Small, true);
        var medium = ThumbnailLayout.For(ThumbnailSize.Medium, true);
        var large = ThumbnailLayout.For(ThumbnailSize.Large, true);

        Assert.True(small.Thumb < medium.Thumb && medium.Thumb < large.Thumb);
        Assert.True(small.IconTile <= medium.IconTile && medium.IconTile < large.IconTile);
        Assert.True(small.ThumbCorner < medium.ThumbCorner && medium.ThumbCorner < large.ThumbCorner);
        Assert.True(small.Badge < medium.Badge && medium.Badge < large.Badge);
    }

    [Fact]
    public void Un_valor_desconocido_es_el_mediano()
    {
        Assert.Equal(ThumbnailLayout.For(ThumbnailSize.Medium, true), ThumbnailLayout.For((ThumbnailSize)42, true));
    }

    [Theory]
    [InlineData(ThumbnailSize.Small)]
    [InlineData(ThumbnailSize.Medium)]
    [InlineData(ThumbnailSize.Large)]
    public void Con_las_miniaturas_apagadas_el_hueco_es_el_de_la_pastilla(ThumbnailSize size)
    {
        var layout = ThumbnailLayout.For(size, showThumbnails: false);

        Assert.Equal(layout.IconTile, layout.Slot);
    }

    [Fact]
    public void Una_linea_corta_por_el_medio_y_varias_por_el_final()
    {
        Assert.Equal(LineBreakMode.MiddleTruncation, ThumbnailLayout.For(ThumbnailSize.Small, true).NameBreakMode);
        Assert.Equal(LineBreakMode.TailTruncation, ThumbnailLayout.For(ThumbnailSize.Large, true).NameBreakMode);
    }

    [Fact]
    public void Publica_todas_las_medidas_como_recursos()
    {
        var resources = new ResourceDictionary();
        var layout = ThumbnailLayout.For(ThumbnailSize.Large, true);

        layout.Apply(resources);

        Assert.Equal(110d, resources[ThumbnailLayout.ThumbKey]);
        Assert.Equal(110d, resources[ThumbnailLayout.SlotKey]);
        Assert.Equal(56d, resources[ThumbnailLayout.IconTileKey]);
        Assert.Equal(new CornerRadius(28), resources[ThumbnailLayout.IconTileCornerKey]);
        Assert.Equal(layout.Glyph, resources[ThumbnailLayout.GlyphKey]);
        Assert.Equal(new CornerRadius(layout.ThumbCorner), resources[ThumbnailLayout.ThumbCornerKey]);
        Assert.Equal(layout.Badge, resources[ThumbnailLayout.BadgeKey]);
        Assert.Equal(new CornerRadius(layout.Badge / 2), resources[ThumbnailLayout.BadgeCornerKey]);
        Assert.Equal(layout.BadgeGlyph, resources[ThumbnailLayout.BadgeGlyphKey]);
        Assert.Equal(2, resources[ThumbnailLayout.NameLinesKey]);
        Assert.Equal(LineBreakMode.TailTruncation, resources[ThumbnailLayout.NameBreakKey]);
        Assert.Equal(2, resources[ThumbnailLayout.DetailLinesKey]);
    }

    [Fact]
    public void La_miniatura_en_disco_vale_para_el_tamano_grande()
    {
        // 110 dp en una pantalla xxhdpi son unos 330 px: 256 px recortados al centro se ven bien;
        // las de 128 px de la version anterior se quedaban cortas.
        Assert.True(Thumbnails.SizePx >= 256);
        var file = new FileItem { Name = "a.jpg", FullPath = "/a.jpg", Size = 1, Modified = DateTime.UnixEpoch };
        Assert.NotEqual(Thumbnails.CacheKey(file, 128), Thumbnails.CacheKey(file));
    }
}

/// <summary>El ajuste guardado: mediano por defecto y a salvo de valores corruptos.</summary>
public sealed class ThumbnailSizeSettingTests : IDisposable
{
    private readonly SettingsService _settings = new(NullLogger<SettingsService>.Instance);

    public ThumbnailSizeSettingTests() => Preferences.Clear();

    public void Dispose() => Preferences.Clear();

    [Fact]
    public void Por_defecto_es_mediano()
    {
        Assert.Equal(ThumbnailSize.Medium, _settings.ThumbnailSize);
    }

    [Fact]
    public void Se_guarda()
    {
        _settings.ThumbnailSize = ThumbnailSize.Large;

        Assert.Equal(ThumbnailSize.Large, new SettingsService(NullLogger<SettingsService>.Instance).ThumbnailSize);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(3)]
    public void Un_valor_corrupto_vuelve_al_mediano(int stored)
    {
        Preferences.Set("thumbnail_size", stored);

        Assert.Equal(ThumbnailSize.Medium, _settings.ThumbnailSize);
    }

    [Fact]
    public void La_logica_de_configuracion_guarda_solo_si_cambia_y_no_al_cargar()
    {
        var settings = new Fakes.MemorySettings();
        var vm = new SettingsViewModel(settings, new LocalizationService(settings, NullLogger<LocalizationService>.Instance),
            new Fakes.FakePermissions(), NullLogger.Instance);

        Assert.Equal(ThumbnailSize.Medium, vm.ThumbnailSize);
        Assert.False(vm.SetThumbnailSize(ThumbnailSize.Medium));

        vm.Loading = true;
        Assert.False(vm.SetThumbnailSize(ThumbnailSize.Large));
        Assert.Equal(ThumbnailSize.Medium, settings.ThumbnailSize);

        vm.Loading = false;
        Assert.True(vm.SetThumbnailSize(ThumbnailSize.Large));
        Assert.Equal(ThumbnailSize.Large, settings.ThumbnailSize);
        Assert.Equal(ThumbnailSize.Large, vm.ThumbnailSize);
    }
}

/// <summary>Las pantallas de verdad: los botones de Configuracion y la lista que crece en el acto.</summary>
public sealed class ThumbnailSizePagesTests : PageHost
{
    private SettingsPage Settings_()
    {
        var page = ServiceHelper.GetRequiredService<SettingsPage>();
        Invoke(page, "OnAppearing");
        return page;
    }

    private static Style Res(string key) => (Style)Application.Current!.Resources[key];

    [Fact]
    public void Los_botones_de_tamano_marcan_el_elegido_y_guardan()
    {
        var page = Settings_();

        Assert.Same(Res("PrimaryButton"), Named<Button>(page, "ThumbMediumButton").Style);
        Assert.Same(Res("OutlineButton"), Named<Button>(page, "ThumbSmallButton").Style);
        Assert.Same(Res("OutlineButton"), Named<Button>(page, "ThumbLargeButton").Style);

        Click(page, "ThumbLargeButton");
        Assert.Equal(ThumbnailSize.Large, Settings.ThumbnailSize);
        Assert.Same(Res("PrimaryButton"), Named<Button>(page, "ThumbLargeButton").Style);
        Assert.Same(Res("OutlineButton"), Named<Button>(page, "ThumbMediumButton").Style);

        Click(page, "ThumbSmallButton");
        Assert.Equal(ThumbnailSize.Small, Settings.ThumbnailSize);
        Assert.Same(Res("PrimaryButton"), Named<Button>(page, "ThumbSmallButton").Style);

        Click(page, "ThumbMediumButton");
        Click(page, "ThumbMediumButton"); // el que ya esta no repinta nada
        Assert.Equal(ThumbnailSize.Medium, Settings.ThumbnailSize);
    }

    [Fact]
    public void Con_las_miniaturas_apagadas_el_tamano_no_se_toca()
    {
        Settings.ShowThumbnails = false;
        var page = Settings_();

        Assert.False(Named<Button>(page, "ThumbLargeButton").IsEnabled);
        Assert.Equal(0.5, Named<VerticalStackLayout>(page, "ThumbnailSizeBlock").Opacity);

        Named<Switch>(page, "ShowThumbnailsSwitch").IsToggled = true;
        Assert.True(Named<Button>(page, "ThumbLargeButton").IsEnabled);
        Assert.Equal(1, Named<VerticalStackLayout>(page, "ThumbnailSizeBlock").Opacity);
    }

    [Fact]
    public void Los_textos_del_tamano_estan_en_los_dos_idiomas()
    {
        foreach (var language in new[] { "es", "en" })
        {
            Loc.SetLanguage(language);
            foreach (var key in new[] { "SettingsThumbnailSize", "SettingsThumbnailSizeHint", "SettingsThumbnailSmall", "SettingsThumbnailMedium", "SettingsThumbnailLarge" })
                Assert.NotEqual(key, L(key));
        }
        Loc.SetLanguage("es");
        Assert.Equal("Grande", L("SettingsThumbnailLarge"));
    }

    [Fact]
    public async Task La_lista_toma_el_tamano_al_aparecer_y_lo_cambia_al_volver_de_configuracion()
    {
        Tmp.File("playa.jpg");
        var page = ServiceHelper.GetRequiredService<MainPage>();
        Invoke(page, "OnAppearing");
        await Settle();

        // Una fila de la lista colgada de la pagina, como en el CollectionView.
        var list = Named<CollectionView>(page, "FilesView");
        var row = (View)list.ItemTemplate.CreateContent();
        row.Parent = list;
        row.BindingContext = new FileItem { Name = "playa.jpg", FullPath = Tmp.Combine("playa.jpg"), Modified = DateTime.Now };
        var slot = row.GetVisualTreeDescendants().OfType<Grid>().Single(g => g.WidthRequest > 0);
        var name = row.GetVisualTreeDescendants().OfType<Label>().First(l => l.Text == "playa.jpg");

        Assert.Equal(72, slot.WidthRequest);
        Assert.Equal(2, name.MaxLines);

        Settings.ThumbnailSize = ThumbnailSize.Large;
        Invoke(page, "OnAppearing");
        await Settle();
        Assert.Equal(110, slot.WidthRequest);
        Assert.Equal(LineBreakMode.TailTruncation, name.LineBreakMode);

        Settings.ThumbnailSize = ThumbnailSize.Small;
        Invoke(page, "OnAppearing");
        await Settle();
        Assert.Equal(44, slot.WidthRequest);
        Assert.Equal(1, name.MaxLines);
        Assert.Equal(LineBreakMode.MiddleTruncation, name.LineBreakMode);

        // Sin miniaturas el hueco es el de la pastilla del icono.
        Settings.ThumbnailSize = ThumbnailSize.Large;
        Settings.ShowThumbnails = false;
        Invoke(page, "OnAppearing");
        await Settle();
        Assert.Equal(56, slot.WidthRequest);
    }
}
