using Avalonia;
using BenchmarkDotNet.Attributes;
using ImageMagick;
using PicView.Avalonia.ImageHandling;

namespace PicView.Benchmarks.Images;

/// <summary>
/// What loading a TIFF costs, as each step to one and each preload of one does: the whole model, with a bitmap for
/// every page.
/// </summary>
[MemoryDiagnoser]
public class TiffLoadBenchmarks
{
    private string _directory = string.Empty;
    private FileInfo _file = null!;

    [Params(1, 5)]
    public int Pages { get; set; }

    [GlobalSetup]
    public void Setup()
    {
        SetDefaults();
        AppBuilder.Configure<Application>().UsePlatformDetect().SetupWithoutStarting();

        _directory = Path.Combine(Path.GetTempPath(), "PicViewTiffBenchmark_" + Guid.NewGuid());
        Directory.CreateDirectory(_directory);
        var path = Path.Combine(_directory, "image.tif");

        // One page of 12 megapixels, or five of 3. The noise makes it compress like a photo, not like a flat fill
        var size = Pages is 1 ? (Width: 4000u, Height: 3000u) : (Width: 2000u, Height: 1500u);
        using var pages = new MagickImageCollection();
        for (var i = 0; i < Pages; i++)
        {
            var page = new MagickImage("gradient:#c08040-#204080",
                new MagickReadSettings { Width = size.Width, Height = size.Height });
            page.AddNoise(NoiseType.Gaussian, 0.4);
            page.Depth = 8;
            page.Settings.Compression = CompressionMethod.LZW;
            pages.Add(page);
        }

        pages.Write(path, MagickFormat.Tiff);
        _file = new FileInfo(path);
    }

    [GlobalCleanup]
    public void Cleanup() => Directory.Delete(_directory, true);

    [Benchmark]
    public uint Load()
    {
        using var model = GetImageModel.GetImageModelSync(_file);
        return model.PixelWidth;
    }

    /*
    .NET 11 preview, X64 RyuJIT, short run (3 warm-ups, 8 iterations of 250 ms). Gen2 is per 1,000 operations.

    Before: the first image decoded on its own, then every page again.

    | Method | Pages |      Mean |   Error |      Gen2 | Allocated |
    |--------|------:|----------:|--------:|----------:|----------:|
    | Load   |     1 | 255.42 ms | 2.71 ms | 2000.0000 |   46.0 MB |
    | Load   |     5 | 208.84 ms | 5.50 ms | 2000.0000 |   57.8 MB |

    After: every page decoded once, the first being the image.

    | Method | Pages |      Mean |   Error |      Gen2 | Allocated |
    |--------|------:|----------:|--------:|----------:|----------:|
    | Load   |     1 | 130.79 ms | 1.56 ms | 1000.0000 |   22.2 KB |
    | Load   |     5 | 164.17 ms | 2.64 ms | 3500.0000 |   33.3 KB |

     */
}
