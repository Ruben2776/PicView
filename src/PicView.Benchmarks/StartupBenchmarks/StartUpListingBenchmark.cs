using BenchmarkDotNet.Attributes;
using PicView.Core.FileSorting;

namespace PicView.Benchmarks.StartupBenchmarks;

/// <summary>
/// What App Start's listing costs before the first image shows (ADR-0005): the folder an opened folder or a
/// Side-by-Side file is listed from, through the one directory listing (ADR-0053), against the copy QuickLoad kept
/// before it, which built its own ordering and read the folder.
/// </summary>
[MemoryDiagnoser]
public class StartUpListingBenchmark
{
    private string _folder = null!;
    private FileInfo _file = null!;
    private DirectoryListing _listing = null!;

    [Params(100, 2_700)]
    public int Files { get; set; }

    [GlobalSetup]
    public void Setup()
    {
        LoadSettings();
        _folder = Path.Combine(Path.GetTempPath(), "PicViewStartUpListing_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_folder);
        for (var i = 0; i < Files; i++)
        {
            File.WriteAllBytes(Path.Combine(_folder, $"image{i:D5}.jpg"), [0]);
        }

        _file = new FileInfo(Path.Combine(_folder, "image00000.jpg"));
        // As at App Start: no tab lists the folder yet and no date was read
        _listing = new DirectoryListing(new DirectoryOrders(), new FileDates(), new FileDates(), string.CompareOrdinal);
    }

    [GlobalCleanup]
    public void Cleanup() => Directory.Delete(_folder, true);

    [Benchmark(Baseline = true)]
    public List<FileInfo> QuickLoadsOwnCopy()
    {
        var ordering = new FileOrdering(DirectoryOrders.Default, string.CompareOrdinal, null,
            DateRule.For(null).Fallback);
        return FileListRetriever.RetrieveFiles(_file, ordering);
    }

    [Benchmark]
    public async Task<IReadOnlyList<FileInfo>> DirectoryListing() =>
        (await _listing.AroundAsync(_file, null, ListingReuse.Any, CancellationToken.None).ConfigureAwait(false))
        .Files;
}
