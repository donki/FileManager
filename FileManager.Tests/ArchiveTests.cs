using System.Formats.Tar;
using System.IO.Compression;
using FileManager.Helpers;
using FileManager.Models;
using FileManager.Services;

namespace FileManager.Tests;

/// <summary>
/// Comprimir y descomprimir. Los comprimidos de muestra estan hechos con otros programas (libarchive,
/// las bibliotecas de Python y py7zr): asi se prueba que se leen los de fuera y no solo los propios. Llevan
/// uno.txt y sub/dos.txt; la contraseña de los protegidos es «secreta».
/// </summary>
public sealed class ArchiveTests : IDisposable
{
    private const string One = "hola mundo, hola mundo, hola mundo\n";

    private static readonly Dictionary<string, string> Samples = new()
    {
        ["plain.7z"] = "N3q8ryccAAMXWlHSnQAAAAAAAAAhAAAAAAAAAOMyqmMANBvJzUS75AWruUA/mc4pg8WuJpsHQNB6//lnqAAAAIEzB64Pz+swFA/r6p4BDWIDjdNMQj8OlxdgWFLQN4yIB1/a4r2NskW92AVwvs0Fz8YV6irnC5HpNOeB76H/8a+OUsWXv8iQUWzhfmHlKMBIe/PIgLkG1yJ0hjOwxitRQj96eWVoE2kqREVdL+cHe5h8IAjvNafJd//4L8AAFwYeAQl/AAcLAQABIwMBAQVdAACAAAyAyQoBP0KBlAAA",
        ["enc.7z"] = "N3q8ryccAAR2PyTvqwAAAAAAAAAWAAAAAAAAAEFpO9cHcWvXNmTsP8tLrravRpD9sqEZYdFH6eLe2O9aq2rFXeAAlACDXQAAgTMHrg/QDv4Rm/AUZ3rNHTuKMm9uj9V4KVZvBczr3dpZ9sJvxPIxYNpbVkOAfhSfDRZk1f6/XI/ZedxgKTR6UmcH3pjsK0+mHfXgFVM57poISglzazONDG+4BH1Jwk73A1dsL9PXNfaSTZ61a50TWDTYFJoY4UKU7ZNGRG1T3AAAAAAXBiABCYCLAAcLAQABISEBGAyAlQAA",
        ["enchdr.7z"] = "N3q8ryccAAQUdFzpwAAAAAAAAAAqAAAAAAAAAHljIYHlvIY+Wlc2XS+S7zBQOrCnwbLrLEAsn9PX7tPKz3Sqj2M7QFaAJwxDWtFSP0VGTXEImI+2O79YMgvFgJamQJdCw8Yr0QdcICtYimuG1Ebp7ORn74QVQ04xLG6S2Abb9V39XaTCKFIudBjlBz9vvpwY0dDU92TtxvTlu+UOC+Iv4jpfkp5XYfVXxgm0YhMVUUSmmQLevf1fNa7pVRlbsYMSkGDC7BHBC1mIYjwKI0frLwUlXlggTLHYESV4XA4lVJcXBiABCYCgAAcLAQABJAbxBwESUw/zBl9oZ+jotEZDasn+Mx4QDICVAAA=",
        ["aes.zip"] = "UEsDBBQACQBjAHJoml0AAAAAAAAAAAAAAAAHACsAdW5vLnR4dHV4CwABBAAAAAAEAAAAAAGZBwABAEFFAwgAVVQNAAcZrS9rGa0vaxmtL2t9acr7XwmaTR6W8awglEQhindLciC6uxVaOh8jIBZKIjMrqsf4AuoAHdqbR2W3UEsHCEmrwRAuAAAAIwAAAFBLAwQUAAkAYwByaJpdAAAAAAAAAAAAAAAACwArAHN1Yi9kb3MudHh0dXgLAAEEAAAAAAQAAAAAAZkHAAIAQUUDCABVVA0ABxmtL2sZrS9rGa0va2zPQO8vNZn9opM5OX+RGEVMfWtUdp6gOu7yyXToGHyO46lQSwcIAAAAACIAAAAEAAAAUEsBAhQDFAAJAGMAcmiaXUmrwRAuAAAAIwAAAAcAIwAAAAAAAAAAALaBAAAAAHVuby50eHR1eAsAAQQAAAAABAAAAAABmQcAAQBBRQMIAFVUBQABGa0va1BLAQIUAxQACQBjAHJoml0AAAAAIgAAAAQAAAALACMAAAAAAAAAAAC2gY4AAABzdWIvZG9zLnR4dHV4CwABBAAAAAAEAAAAAAGZBwACAEFFAwgAVVQFAAEZrS9rUEsFBgAAAAACAAIAtAAAABQBAAAAAA==",
        ["crypto.zip"] = "UEsDBBQACQAIAHJoml0AAAAAAAAAAAAAAAAHACAAdW5vLnR4dHV4CwABBAAAAAAEAAAAAFVUDQAHGa0vaxmtL2sZrS9rXpsERH/RYHRmpy1fbcf+Ien+xWGI12I0wbbTNBb1UEsHCEmrwRAeAAAAIwAAAFBLAwQUAAkACAByaJpdAAAAAAAAAAAAAAAACwAgAHN1Yi9kb3MudHh0dXgLAAEEAAAAAAQAAAAAVVQNAAcZrS9rGa0vaxmtL2s2mnKZgEem2cgsrqtTaIXKmclQSwcIfvBMMhIAAAAEAAAAUEsBAhQDFAAJAAgAcmiaXUmrwRAeAAAAIwAAAAcAGAAAAAAAAAAAALaBAAAAAHVuby50eHR1eAsAAQQAAAAABAAAAABVVAUAARmtL2tQSwECFAMUAAkACAByaJpdfvBMMhIAAAAEAAAACwAYAAAAAAAAAAAAtoFzAAAAc3ViL2Rvcy50eHR1eAsAAQQAAAAABAAAAABVVAUAARmtL2tQSwUGAAAAAAIAAgCeAAAA3gAAAAAA",
        ["a.tar.xz"] = "/Td6WFoAAATm1rRGAgAhARYAAAB0L+Wj4A3/AJBdADqbij0Jn2D47Lereswo5Dkb9y43SjPz4ZglVIEnxnvLGRP/ogX3kqOUldFWbAIOtZvQa6vY+tzA539UNrZtr1/E0o/OyifK9SS+2y+ZJEvF7tsdOGXbcuaP/Yt1CKmlhdO9NXS3A5D2r3nbpkW1XYbUsfRWTDFnrda+DZysis3FZWoUZBoilWhq3lngBZ54YAAKQLUJy0RZvgABrAGAHAAA18COaLHEZ/sCAAAAAARZWg==",
        ["a.tar.bz2"] = "QlpoOTFBWSZTWZyJ988AALPbktOQQAX/hAIkdEeeQAQAABAACDAAuaGDTRpphMTJgIGmEaTUZPUAAGgAAikoZGQaaaAxDTR6lTkVyLKmdZCUosQpbbGTQDpRNauXzcNJ0kNBc29Num4wayuMTc7yFaWBWHuwhffhwaHA2GJwYYwIEqFBFeGkSPfcFVoVdGkYMkJXNUtG9D24OZm/vXAl1ZOoPjRmyL2g1M9czF+kE2ybYSU/i7kinChITkT754A=",
        ["a.tar.zst"] = "KLUv/WAADdUEAPIFExiQpy0GAERQ11a1gXJ30m5vsZvRr+5slBZnTeIZftaUIln8qvoPCOkAKrDmSIcyDFuYIAx00kVQy3bZYRZ6dsXq8P8rM3+CEkiwRwobAJmFqgA0IAAF0IBt8rI6xoBKQIcD5jHogXlmgLAAGFALQPAAOawCEwCCkkAFx81Q90VJyE0KgAawIcBvkAYFGC9mGgDdSrBzAlw=",
        ["uno.txt.xz"] = "/Td6WFoAAATm1rRGAgAhARYAAAB0L+Wj4AAiABRdADQbyc1Eu+QFq7lAP5nOKYPDCcAAAKT3Zl8PcxnQAAEwI6ryp10ftvN9AQAAAAAEWVo=",
    };

    internal static string EncryptedZip => Samples["aes.zip"];

    private readonly TempFolder _tmp = new();
    private readonly ArchiveService _service = new();

    public void Dispose() => _tmp.Dispose();

    private string Sample(string name)
    {
        var path = _tmp.Combine(name);
        File.WriteAllBytes(path, Convert.FromBase64String(Samples[name]));
        return path;
    }

    /// <summary>Ni carpetas ni ficheros provisionales.</summary>
    private void AssertNothingHalfDone() =>
        Assert.DoesNotContain(Directory.EnumerateFileSystemEntries(_tmp.Path), e => Path.GetFileName(e).StartsWith('.'));

    [Theory]
    [InlineData("plain.7z", "plain")]
    [InlineData("a.tar.xz", "a")]
    [InlineData("a.tar.bz2", "a")]
    [InlineData("a.tar.zst", "a")]
    public async Task Extracts_ArchivesMadeElsewhere_IntoANewFolder(string sample, string folder)
    {
        var result = await _service.ExtractAsync(Sample(sample), _tmp.Path, intoFolder: true);

        Assert.Equal(new[] { _tmp.Combine(folder) }, result.Created);
        Assert.Empty(result.Skipped);
        Assert.Equal(One, File.ReadAllText(_tmp.Combine(folder, "uno.txt")).ReplaceLineEndings("\n"));
        Assert.Equal("dos\n", File.ReadAllText(_tmp.Combine(folder, "sub", "dos.txt")).ReplaceLineEndings("\n"));
        AssertNothingHalfDone();
    }

    [Fact]
    public async Task ASingleCompressedFile_ComesOutWithItsName()
    {
        await _service.ExtractAsync(Sample("uno.txt.xz"), _tmp.Path, intoFolder: false);
        Assert.Equal(One, File.ReadAllText(_tmp.Combine("uno.txt")).ReplaceLineEndings("\n"));
    }

    [Theory]
    [InlineData("aes.zip")]
    [InlineData("crypto.zip")]
    [InlineData("enc.7z")]
    [InlineData("enchdr.7z")]
    public async Task WithPassword_AsksForIt_RejectsAWrongOne_AndOpensWithTheRightOne(string sample)
    {
        var path = Sample(sample);

        Assert.False((await Assert.ThrowsAsync<ArchivePasswordException>(() => _service.ExtractAsync(path, _tmp.Path, true))).Wrong);
        Assert.True((await Assert.ThrowsAsync<ArchivePasswordException>(() => _service.ExtractAsync(path, _tmp.Path, true, "mala"))).Wrong);
        AssertNothingHalfDone();
        Assert.Single(Directory.EnumerateFileSystemEntries(_tmp.Path));

        var folder = Assert.Single((await _service.ExtractAsync(path, _tmp.Path, true, "secreta")).Created);
        Assert.Equal(One, File.ReadAllText(Path.Combine(folder, "uno.txt")).ReplaceLineEndings("\n"));
        Assert.True(File.Exists(Path.Combine(folder, "sub", "dos.txt")));
    }

    [Theory]
    [InlineData(ArchiveFormat.Zip)]
    [InlineData(ArchiveFormat.TarGz)]
    [InlineData(ArchiveFormat.Tar)]
    public async Task WhatIsCompressed_ComesBackTheSame(ArchiveFormat format)
    {
        var big = new byte[3_000_000];
        new Random(7).NextBytes(big);
        Directory.CreateDirectory(_tmp.Combine("src", "Fotos ñ", "vacia"));
        File.WriteAllBytes(_tmp.Combine("src", "Fotos ñ", "grande.bin"), big);
        File.WriteAllText(_tmp.Combine("src", "vacio.txt"), "");
        var date = new DateTime(2024, 5, 6, 7, 8, 10);
        File.SetLastWriteTime(_tmp.Combine("src", "vacio.txt"), date);
        var target = _tmp.Combine("todo" + ArchiveService.ExtensionFor(format));
        var seen = new List<TransferProgress>();

        await _service.CompressAsync(new[] { _tmp.Combine("src", "Fotos ñ"), _tmp.Combine("src", "vacio.txt") }, target, format,
            progress: new Recorder(seen));
        Assert.Equal(1, seen[^1].Fraction);
        Assert.Equal(3_000_000, seen[^1].BytesTotal);

        await _service.ExtractAsync(target, _tmp.Path, intoFolder: true);
        Assert.Equal(big, File.ReadAllBytes(_tmp.Combine("todo", "Fotos ñ", "grande.bin")));
        Assert.True(Directory.Exists(_tmp.Combine("todo", "Fotos ñ", "vacia")));
        Assert.Equal(0, new FileInfo(_tmp.Combine("todo", "vacio.txt")).Length);
        Assert.Equal(date, File.GetLastWriteTime(_tmp.Combine("todo", "vacio.txt")));
        AssertNothingHalfDone();
    }

    [Fact]
    public async Task Here_NeverReplacesWhatWasThere()
    {
        var zip = _tmp.Combine("x.zip");
        await _service.CompressAsync(new[] { _tmp.File("in/a.txt", "nuevo") }, zip, ArchiveFormat.Zip);
        _tmp.File("a.txt", "mio");

        var first = await _service.ExtractAsync(zip, _tmp.Path, intoFolder: false);

        Assert.Equal(new[] { _tmp.Combine("a (2).txt") }, first.Created);
        Assert.Equal("mio", File.ReadAllText(_tmp.Combine("a.txt")));
        Assert.Equal("nuevo", File.ReadAllText(_tmp.Combine("a (2).txt")));

        _tmp.Dir("x");
        var folder = await _service.ExtractAsync(zip, _tmp.Path, intoFolder: true);
        Assert.Equal(new[] { _tmp.Combine("x (2)") }, folder.Created);
    }

    [Fact]
    public async Task EntriesThatPointOutsideTheFolder_AreLeftOut()
    {
        var inner = _tmp.Dir("inner");
        var zip = Path.Combine(inner, "malo.zip");
        using (var z = ZipFile.Open(zip, ZipArchiveMode.Create))
            foreach (var name in new[] { "../fuera.txt", "..\\fuera2.txt", "/abs.txt", "bien.txt" })
                using (var w = new StreamWriter(z.CreateEntry(name).Open()))
                    w.Write("x");

        var result = await _service.ExtractAsync(zip, inner, intoFolder: true);

        Assert.Equal(2, result.Skipped.Count);
        Assert.False(File.Exists(_tmp.Combine("fuera.txt")));
        Assert.False(File.Exists(_tmp.Combine("fuera2.txt")));
        Assert.Equal(new[] { "abs.txt", "bien.txt" }, Directory.EnumerateFiles(Path.Combine(inner, "malo")).Select(Path.GetFileName).Order());
    }

    [Fact]
    public async Task LinksInsideATar_AreLeftOut_AndRepeatedNamesAreKept()
    {
        var path = _tmp.Combine("l.tar");
        using (var tar = new TarWriter(File.Create(path)))
        {
            tar.WriteEntry(new PaxTarEntry(TarEntryType.SymbolicLink, "enlace") { LinkName = "/etc/passwd" });
            for (var i = 0; i < 2; i++)
                tar.WriteEntry(new PaxTarEntry(TarEntryType.RegularFile, "b:c.txt") { DataStream = new MemoryStream(new byte[] { 1 }) });
        }

        var result = await _service.ExtractAsync(path, _tmp.Path, intoFolder: true);

        Assert.Equal(new[] { "enlace" }, result.Skipped);
        Assert.Equal(new[] { "b_c (2).txt", "b_c.txt" }, Directory.EnumerateFileSystemEntries(_tmp.Combine("l")).Select(Path.GetFileName).Order(StringComparer.Ordinal));
    }

    [Theory]
    [InlineData("noes.zip")]
    [InlineData("noes.7z")]
    [InlineData("noes.gz")]
    public async Task SomethingThatIsNotAnArchive_IsReportedAsDamaged(string name)
    {
        var path = _tmp.File(name, "esto no es un comprimido, solo texto");
        await Assert.ThrowsAsync<ArchiveDamagedException>(() => _service.ExtractAsync(path, _tmp.Path, true));
        AssertNothingHalfDone();
    }

    [Theory]
    [InlineData("plain.7z")]
    [InlineData("a.tar.xz")]
    [InlineData("a.tar.bz2")]
    [InlineData("a.tar.zst")]
    public async Task ACutArchive_IsReportedAsDamaged_AndLeavesNothing(string name)
    {
        var path = Sample(name);
        var bytes = File.ReadAllBytes(path);
        File.WriteAllBytes(path, bytes[..(bytes.Length / 2)]);

        await Assert.ThrowsAsync<ArchiveDamagedException>(() => _service.ExtractAsync(path, _tmp.Path, true));

        Assert.Equal(new[] { path }, Directory.EnumerateFileSystemEntries(_tmp.Path));
    }

    [Fact]
    public async Task ACorruptEntry_IsReportedAsDamaged()
    {
        var zip = _tmp.Combine("x.zip");
        using (var z = ZipFile.Open(zip, ZipArchiveMode.Create))
        using (var w = new StreamWriter(z.CreateEntry("a.txt", CompressionLevel.NoCompression).Open()))
            w.Write("CONTENIDO");
        var bytes = File.ReadAllBytes(zip);
        bytes[bytes.AsSpan().IndexOf("CONTENIDO"u8)] = (byte)'X';
        File.WriteAllBytes(zip, bytes);

        await Assert.ThrowsAsync<ArchiveDamagedException>(() => _service.ExtractAsync(zip, _tmp.Path, true));
    }

    [Fact]
    public async Task Cancelling_LeavesNothingHalfDone()
    {
        var source = _tmp.Combine("grande.bin");
        File.WriteAllBytes(source, new byte[5_000_000]);
        var zip = _tmp.Combine("g.zip");

        using (var cts = new CancellationTokenSource())
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
                _service.CompressAsync(new[] { source }, zip, ArchiveFormat.Zip, cts.Token, new CancelWhenStarted(cts)));
        Assert.Equal(new[] { source }, Directory.EnumerateFileSystemEntries(_tmp.Path));

        await _service.CompressAsync(new[] { source }, zip, ArchiveFormat.Zip);
        using (var cts = new CancellationTokenSource())
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
                _service.ExtractAsync(zip, _tmp.Path, true, null, cts.Token, new CancelWhenStarted(cts)));
        Assert.Equal(2, Directory.EnumerateFileSystemEntries(_tmp.Path).Count());
    }

    [Fact]
    public async Task Compress_KeepsTwoItemsWithTheSameName_AndFailsIfOneIsMissing()
    {
        var zip = _tmp.Combine("x.zip");
        await _service.CompressAsync(new[] { _tmp.File("A/n.txt"), _tmp.File("B/n.txt"), _tmp.Dir("A/D"), _tmp.Dir("B/D") }, zip, ArchiveFormat.Zip);
        using (var z = ZipFile.OpenRead(zip))
            Assert.Equal(new[] { "n.txt", "n (2).txt", "D/", "D (2)/" }, z.Entries.Select(e => e.FullName));

        await Assert.ThrowsAsync<FileNotFoundException>(() =>
            _service.CompressAsync(new[] { _tmp.Combine("no") }, _tmp.Combine("y.zip"), ArchiveFormat.Zip));
        Assert.False(File.Exists(_tmp.Combine("y.zip")));
    }

    [Theory]
    [InlineData("/x/fotos.tar.gz", true, "fotos")]
    [InlineData("/x/Fotos.ZIP", true, "Fotos")]
    [InlineData("/x/v1.2.7z", true, "v1.2")]
    [InlineData("/x/a.rar", false, "a")]
    [InlineData("/x/.zip", false, "")]
    [InlineData("/x/foto.jpg", false, "foto")]
    public void NamesAndFormats(string path, bool can, string baseName)
    {
        Assert.Equal(can, _service.CanExtract(path));
        Assert.Equal(baseName, ArchiveService.BaseName(path));
    }

    [Fact]
    public void Share_AsZip_PutsEverythingInOneZip()
    {
        var work = _tmp.Combine("cache");
        var a = _tmp.File("Viaje/a.txt");
        var d = _tmp.Dir("Viaje/D");

        Assert.Equal(Path.Combine(work, "Viaje.zip"), Assert.Single(SharePreparer.Prepare(new[] { a, d }, work, asZip: true)));
        using (var z = ZipFile.OpenRead(Path.Combine(work, "Viaje.zip")))
            Assert.Equal(new[] { "a.txt", "D/" }, z.Entries.Select(e => e.FullName));
        Assert.Equal(Path.Combine(work, "a.zip"), Assert.Single(SharePreparer.Prepare(new[] { a }, work, asZip: true)));
        Assert.Equal(Path.Combine(work, "D.zip"), Assert.Single(SharePreparer.Prepare(new[] { d }, work, asZip: true)));
    }

    private sealed class Recorder(List<TransferProgress> seen) : IProgress<TransferProgress>
    {
        public void Report(TransferProgress value) => seen.Add(value);
    }

    private sealed class CancelWhenStarted(CancellationTokenSource cts) : IProgress<TransferProgress>
    {
        public void Report(TransferProgress value) => cts.Cancel();
    }
}
