using BenchmarkDotNet.Attributes;
using PicView.Core.FileSorting;

namespace PicView.Benchmarks.FileSorting;

/// <summary>
/// Sorting the files of a big folder as opening it does: by name with the natural comparison Linux and macOS use, and
/// by date with every file's date read.
/// </summary>
[MemoryDiagnoser]
public class FileSortBenchmarks
{
    private const int Files = 10_000;

    private string _directory = string.Empty;
    private FileInfo[] _files = [];
    private FileOrdering _byName = null!;
    private FileOrdering _byDate = null!;

    [GlobalSetup]
    public async Task Setup()
    {
        _directory = Path.Combine(Path.GetTempPath(), "PicViewSortBenchmark_" + Guid.NewGuid());
        Directory.CreateDirectory(_directory);
        for (var i = 0; i < Files; i++)
        {
            // Named as a camera does, by day and a running number
            await File.WriteAllBytesAsync(
                Path.Combine(_directory, $"IMG_202{i % 6}{i % 9 + 1:D2}{i % 28 + 1:D2}_{i:D6}.jpg"), []);
        }

        // Listed as the app lists a folder, so each file's times are read with the listing. Shuffled the same every run
        _files = new DirectoryInfo(_directory).GetFiles();
        new Random(1).Shuffle(_files);

        var dates = new FileDates(new DateByName());
        await dates.ReadAsync(_files);
        _byName = new FileOrdering(new FileOrder(SortFilesBy.Name, true), NaturalStringComparer.Compare);
        _byDate = new FileOrdering(new FileOrder(SortFilesBy.Date, true), string.CompareOrdinal, dates.Known);
    }

    [GlobalCleanup]
    public void Cleanup() => Directory.Delete(_directory, true);

    [Benchmark]
    public int NaturalName() => _byName.Sort(_files).Count;

    [Benchmark]
    public int Date() => _byDate.Sort(_files).Count;

    // A date per file, the same every run and shared by a few files
    private sealed class DateByName : IFileDateSource
    {
        public DateTime? DateOf(string path)
        {
            var hash = 17;
            foreach (var character in Path.GetFileName(path.AsSpan()))
            {
                hash = unchecked(hash * 31 + character);
            }

            return new DateTime(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddMinutes(hash & 0xFFFF);
        }
    }

    /*
    .NET 11 preview, X64 RyuJIT, short run (3 warm-ups, 8 iterations of 250 ms). Gen2 is per 1,000 operations.

    Before: each number in a name copied out to compare it, and both dates looked up for every comparison.

    | Method      |     Mean |   Error | Gen2 | Allocated |
    |-------------|---------:|--------:|-----:|----------:|
    | NaturalName |  5.63 ms | 0.14 ms |    - |   18.3 MB |
    | Date        | 23.32 ms | 0.07 ms |    - |   78.2 KB |

    After: numbers compared as spans of the names, and each date looked up once ahead of the sort.

    | Method      |    Mean |   Error |    Gen2 | Allocated |
    |-------------|--------:|--------:|--------:|----------:|
    | NaturalName | 3.51 ms | 0.01 ms |       - |   78.2 KB |
    | Date        | 1.68 ms | 0.01 ms | 31.2500 |  234.5 KB |

     */
}
