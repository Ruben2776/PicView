using BenchmarkDotNet.Attributes;
using PicView.Benchmarks.Gallery;
using PicView.Core.Models;
using PicView.Core.Navigation;
using PicView.Core.Navigation.Interfaces;
using PicView.Core.ViewModels;

namespace PicView.Benchmarks.Navigation;

/// <summary>
/// What listing an archive's pages costs in all while it is extracted: each page is inserted on its own as soon as it
/// is written, so a cost per page that grows with the list is quadratic over the archive.
/// </summary>
[MemoryDiagnoser]
public class ArchiveListingBenchmarks
{
    private string _directory = string.Empty;
    private string[] _paths = [];
    private TabViewModel _tab = null!;
    private IImageIterator _iterator = null!;

    [Params(200, 1000, 5000)]
    public int Pages { get; set; }

    [GlobalSetup]
    public void Setup()
    {
        _directory = Path.Combine(Path.GetTempPath(), "PicViewArchiveBenchmark_" + Guid.NewGuid());
        Directory.CreateDirectory(_directory);
        _paths = new string[Pages];
        for (var i = 0; i < Pages; i++)
        {
            _paths[i] = Path.Combine(_directory, $"page_{i:D5}.jpg");
            File.WriteAllBytes(_paths[i], []);
        }

        _tab = GalleryLoadBenchmarks.NewTab(new SharedImageCache(static file => new ImageModel { FileInfo = file }),
            new FileInfo(_paths[0]));
        _iterator = _tab.ImageIterator!;
    }

    [GlobalCleanup]
    public void Cleanup()
    {
        _tab.Dispose();
        Directory.Delete(_directory, true);
    }

    [Benchmark]
    public int ListPages()
    {
        // Opened in the middle, and extracted by turns after and before the start, as the app does
        var start = Pages / 2;
        _iterator.Initialize([new FileInfo(_paths[start])]);
        for (var i = 1; i <= start; i++)
        {
            if (start + i < Pages)
            {
                _iterator.InsertMissing([_paths[start + i]], _directory);
            }

            _iterator.InsertMissing([_paths[start - i]], _directory);
        }

        return _iterator.Files.Count;
    }

    /*
    .NET 11 preview, X64 RyuJIT, short run (3 warm-ups, 8 iterations of 250 ms). Gen2 is per 1,000 operations.

    Before: the cache copied and indexed the whole list for every page.

    | Method    | Pages |      Mean |   Error |       Gen2 | Allocated |
    |-----------|------:|----------:|--------:|-----------:|----------:|
    | ListPages |   200 |   4.73 ms | 0.08 ms |          - |    2.0 MB |
    | ListPages |  1000 |  49.75 ms | 0.71 ms |          - |   36.1 MB |
    | ListPages |  5000 | 865.81 ms | 4.66 ms | 60000.0000 |  835.0 MB |

    After: the cache updates its index for the pages that moved, and keeps the list it is given.

    | Method    | Pages |      Mean |   Error | Gen2 | Allocated |
    |-----------|------:|----------:|--------:|-----:|----------:|
    | ListPages |   200 |   3.96 ms | 0.02 ms |    - |  820.6 KB |
    | ListPages |  1000 |  29.14 ms | 0.19 ms |    - |    7.0 MB |
    | ListPages |  5000 | 402.89 ms | 7.63 ms |    - |  111.5 MB |

     */
}
