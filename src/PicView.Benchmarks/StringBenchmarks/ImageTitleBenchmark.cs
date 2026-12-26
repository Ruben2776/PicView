using BenchmarkDotNet.Attributes;
using Cysharp.Text;
using PicView.Benchmarks.Resources;
using PicView.Core.Extensions;
using PicView.Core.Localization;
using PicView.Core.Titles;

namespace PicView.Benchmarks.StringBenchmarks;

/// <summary>
/// The title built on every navigation: <see cref="ImageTitleFormatter.GenerateTitleStrings(ImageTitleInfo, int)"/>.
/// Each benchmark builds the titles of twelve images, so divide by twelve for the cost of one navigation.
/// </summary>
[MemoryDiagnoser] // track allocations
public class ImageTitleBenchmark
{
    private const int MaxSize = 12;
    private const int Zoom = 100; // navigation resets the zoom, so the title has no percentage

    private static readonly (string Name, int Length, uint Width, uint Height)[] Images =
    [
        ("IMG_20240101_123456.jpg", 3_481_600, 4032, 3024),
        ("IMG_20240101_123501.jpg", 2_936_012, 4032, 3024),
        ("screenshot.png", 215_030, 1920, 1080),
        ("wallpaper-3840x2160.webp", 1_572_864, 3840, 2160),
        ("scan0001.tif", 26_214_400, 2480, 3508),
        ("portrait.heic", 1_843_201, 3024, 4032),
        ("icon.ico", 900, 256, 256),
        ("panorama_final_v2.jpg", 9_437_184, 12000, 3317),
        ("DSC01234.ARW", 25_165_824, 6000, 4000),
        ("animation.gif", 524_288, 480, 270),
        ("logo.svg", 4_096, 512, 512),
        ("photo with spaces (1).jpeg", 734_003, 1753, 1090)
    ];

    private string? _directory;
    private ImageTitleInfo[]? _infos;

    [GlobalSetup]
    public void Setup()
    {
        SetDefaults();
        TranslationManager.LoadLanguage(Settings.UIProperties.UserLanguage);

        // Real files, as the title reads FileInfo.Exists and FileInfo.Length (both cached after the first read)
        _directory = Path.Combine(Path.GetTempPath(), "PicViewImageTitleBenchmark");
        Directory.CreateDirectory(_directory);
        _infos = new ImageTitleInfo[MaxSize];
        for (var i = 0; i < MaxSize; i++)
        {
            var (name, length, width, height) = Images[i];
            var path = Path.Combine(_directory, name);
            using (var stream = File.Create(path))
            {
                stream.SetLength(length);
            }

            var fileInfo = new FileInfo(path);
            _ = fileInfo.Exists;
            _ = fileInfo.Length;
            _ = fileInfo.Name;
            _infos[i] = new ImageTitleInfo(fileInfo, width, height, i, MaxSize);
        }
    }

    [GlobalCleanup]
    public void Cleanup()
    {
        if (_directory is not null && Directory.Exists(_directory))
        {
            Directory.Delete(_directory, true);
        }
    }

    [Benchmark(Baseline = true)]
    public int Initial()
    {
        var length = 0;
        for (var i = 0; i < MaxSize; i++)
        {
            var titles = GenerateTitleStrings_Initial(_infos![i].FileInfo.Name, _infos[i], Zoom);
            length += titles.BaseTitle.Length + titles.TitleWithAppName.Length + titles.FilePathTitle.Length;
        }

        return length;
    }

    [Benchmark]
    public int Current()
    {
        var length = 0;
        for (var i = 0; i < MaxSize; i++)
        {
            var titles = ImageTitleFormatter.GenerateTitleStrings(_infos![i], Zoom);
            length += titles.BaseTitle.Length + titles.TitleWithAppName.Length + titles.FilePathTitle.Length;
        }

        return length;
    }

    /// <summary>
    /// The formatter as it was: the aspect ratio and the file size are each formatted into a string of their own
    /// and copied into the builder, and the full-path title is found by searching the finished title for the name.
    /// </summary>
    public static WindowTitles GenerateTitleStrings_Initial(string displayName, ImageTitleInfo info, int zoom)
    {
        using var sb = ZString.CreateStringBuilder(true);

        sb.Append(displayName);
        sb.Append(' ');
        sb.Append(info.Index + 1);
        sb.Append('/');
        sb.Append(info.FileCount);
        sb.Append(' ');
        sb.Append(info.FileCount == 1 ? TranslationManager.Translation?.File : TranslationManager.Translation?.Files);
        sb.Append(" (");
        sb.Append(info.Width);
        sb.Append(" x ");
        sb.Append(info.Height);
        sb.Append(FormatAspectRatio_Initial(info.Width, info.Height));
        sb.Append(") ");
        if (info.FileInfo is not null && info.FileInfo.Exists)
        {
            sb.Append(GetReadableFileSize_Initial(info.FileInfo.Length));
        }

        var zoomString = zoom is 0 or 100 ? null : StringExtensions.CombineWithPercentage(zoom);
        if (zoomString is not null)
        {
            sb.Append(", ");
            sb.Append(zoomString);
        }

        var baseTitle = sb.ToString();

        sb.Append(" - ");
        sb.Append(StringExtensions.AppName);
        var fullTitle = sb.ToString();
        var filePathTitle = baseTitle.Replace(info.FileInfo.Name, info.FileInfo.FullName);

        return new WindowTitles
        {
            BaseTitle = baseTitle,
            TitleWithAppName = fullTitle,
            FilePathTitle = filePathTitle
        };
    }

    private static string FormatAspectRatio_Initial(uint width, uint height)
    {
        if (width <= 0 || height <= 0)
        {
            return string.Empty;
        }

        var gcd = AspectRatioFormatter.GCD(width, height);
        var aspectX = width / gcd;
        var aspectY = height / gcd;

        if (aspectX > 48 || aspectY > 18)
        {
            return string.Empty;
        }

        Span<char> buffer = stackalloc char[32];
        var charsWritten = 0;

        buffer[charsWritten++] = ',';
        buffer[charsWritten++] = ' ';

        aspectX.TryFormat(buffer[charsWritten..], out var written);
        charsWritten += written;

        buffer[charsWritten++] = ':';

        aspectY.TryFormat(buffer[charsWritten..], out written);
        charsWritten += written;

        return new string(buffer[..charsWritten]);
    }

    // The file size formatter as it was, which is the winner of FileSizeBenchmark
    private static string GetReadableFileSize_Initial(long fileSize) =>
        FileExtensionsTestResource.GetReadableFileSize(fileSize);

    /*

     * Summary *

    BenchmarkDotNet v0.16.0-preview.1, Windows 11 (10.0.26300.9974)
    AMD Ryzen 7 9800X3D 4.70GHz, 1 CPU, 8 logical and 8 physical cores
    Memory: 61.65 GB Total, 28.34 GB Available
    .NET SDK 11.0.100
      [Host]     : .NET 11.0.0 (11.0.0, 11.0.26.53018), X64 RyuJIT x86-64-v4
      DefaultJob : .NET 11.0.0 (11.0.0, 11.0.26.53018), X64 RyuJIT x86-64-v4

    Twelve titles per invocation.

    Before the change, when Current still ran the same code as Initial:

    | Method  | Mean       | Error    | StdDev   | Ratio | RatioSD | Gen0   | Allocated | Alloc Ratio |
    |-------- |-----------:|---------:|---------:|------:|--------:|-------:|----------:|------------:|
    | Initial | 1,085.5 ns | 15.31 ns | 14.32 ns |  1.00 |    0.00 | 0.1411 |   6.97 KB |        1.00 |
    | Current |   956.1 ns | 17.90 ns | 18.38 ns |  0.88 |    0.02 | 0.1421 |   6.97 KB |        1.00 |

    After (details built once, aspect ratio and file size written straight into the builder, no Replace):

    | Method  | Mean       | Error    | StdDev   | Ratio | Gen0   | Allocated | Alloc Ratio |
    |-------- |-----------:|---------:|---------:|------:|-------:|----------:|------------:|
    | Initial | 1,092.1 ns | 17.19 ns | 20.46 ns |  1.00 | 0.1411 |   6.97 KB |        1.00 |
    | Current |   758.9 ns |  6.59 ns |  5.84 ns |  0.70 | 0.1268 |   6.23 KB |        0.89 |

    Initial and Current differed by 12% in time while they were the same code, so compare Current with Current:
    956 ns to 759 ns. Allocated bytes are exact: two strings fewer per title.

     */
}
