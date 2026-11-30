using PicView.Core.FileSorting;

namespace PicView.Tests.FileSorting;

/// <summary>
/// A directory is listed in one place, whoever lists it: a tab's Load, App Start or Batch Resize.
/// </summary>
// The Default File Order and Include Subdirectories are read from the settings record, which other tests change too
[Collection("Sequential")]
public class DirectoryListingTests : IDisposable
{
    private static readonly DateTime BaseTime = new(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc);

    private readonly string _root = Path.Combine(Path.GetTempPath(), "PicViewDirectoryListing_" + Guid.NewGuid().ToString("N"));

    public DirectoryListingTests()
    {
        SetDefaults();
        Directory.CreateDirectory(_root);
    }

    public void Dispose()
    {
        SetDefaults();
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, true);
        }
    }

    // A file whose size and last write time grow with its rank
    private FileInfo Create(string relativePath, int rank)
    {
        var path = Path.Combine(_root, relativePath);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, new byte[rank * 10 + 1]);
        File.SetLastWriteTimeUtc(path, BaseTime.AddDays(rank));
        return new FileInfo(path);
    }

    private static string[] Names(IEnumerable<FileInfo> files) => files.Select(f => f.Name).ToArray();

    private static DirectoryListing ListingWith(DirectoryOrders? orders = null) =>
        new(orders ?? new DirectoryOrders(), new FileDates(), new FileDates(), string.CompareOrdinal);

    [Fact]
    public async Task FolderAsync_ListsTheFolderInTheDefaultFileOrder()
    {
        Settings.Sorting.SortPreference = (int)SortFilesBy.FileSize;
        Settings.Sorting.Ascending = true;
        Create("a.jpg", 3);
        Create("b.jpg", 1);
        Create("c.jpg", 2);

        var listing = await ListingWith().FolderAsync(_root, ListingReuse.None, TestContext.Current.CancellationToken);

        Assert.Equal(["b.jpg", "c.jpg", "a.jpg"], Names(listing.Files));
        Assert.Equal(new FileOrder(SortFilesBy.FileSize, true), listing.Ordering.Order);
        Assert.Equal(_root, listing.Directory);
        Assert.Null(listing.Followed);
    }

    [Fact]
    public async Task AroundAsync_FileInsideTheRoot_ListsTheRootWithItsSubfolders()
    {
        Settings.Sorting.IncludeSubDirectories = true;
        var root = Path.Combine(_root, "Photos");
        Create("Photos/a.jpg", 1);
        var deep = Create("Photos/2023/b.jpg", 2);

        var listing = await ListingWith().AroundAsync(deep, root, ListingReuse.None,
            TestContext.Current.CancellationToken);

        Assert.Equal(root, listing.Directory);
        Assert.True(listing.WithSubdirectories);
        Assert.Equal(["a.jpg", "b.jpg"], Names(listing.Files));
    }

    [Fact]
    public async Task AroundAsync_FileInAFolderNamedLikeTheRoot_ListsTheFilesOwnFolder()
    {
        // The remembered start-up directory C:\Photos is a prefix of C:\Photos 2023's name, but does not hold it
        Settings.Sorting.IncludeSubDirectories = true;
        var root = Path.Combine(_root, "Photos");
        Create("Photos/a.jpg", 1);
        var file = Create("Photos 2023/b.jpg", 2);
        Create("Photos 2023/c.jpg", 3);

        var listing = await ListingWith().AroundAsync(file, root, ListingReuse.None,
            TestContext.Current.CancellationToken);

        Assert.Equal(file.DirectoryName, listing.Directory);
        Assert.Equal(["b.jpg", "c.jpg"], Names(listing.Files));
    }

    [Fact]
    public async Task AroundAsync_RootWithoutSubfolders_ListsTheFilesOwnFolder()
    {
        // Without subdirectories, a file deeper in the root is not among the root's files
        var root = Path.Combine(_root, "Photos");
        Create("Photos/a.jpg", 1);
        var deep = Create("Photos/2023/b.jpg", 2);

        var listing = await ListingWith().AroundAsync(deep, root, ListingReuse.None,
            TestContext.Current.CancellationToken);

        Assert.Equal(deep.DirectoryName, listing.Directory);
        Assert.Equal(["b.jpg"], Names(listing.Files));
    }

    [Fact]
    public void IsInside_TheFilesystemRoot_HoldsEveryFile()
    {
        var file = Create("a.jpg", 1);

        Assert.True(DirectoryListing.IsInside(file, Path.GetPathRoot(file.FullName)!));
    }

    [Fact]
    public async Task FolderAsync_Following_ListsInTheFileManagersOrder()
    {
        Settings.Sorting.FollowSystemSorting = true;
        Create("a.jpg", 3);
        Create("b.jpg", 1);
        Create("c.jpg", 2);
        var shown = new FileOrder(SortFilesBy.FileSize, false);
        var orders = new DirectoryOrders(new FileManager { Shown = { [_root] = shown } });

        var listing = await ListingWith(orders).FolderAsync(_root, ListingReuse.None,
            TestContext.Current.CancellationToken);

        Assert.Equal(shown, listing.Followed);
        Assert.Equal(shown, listing.Ordering.Order);
        Assert.Equal(["a.jpg", "c.jpg", "b.jpg"], Names(listing.Files));
    }

    [Fact]
    public async Task AroundAsync_Following_FileListedFromTheRoot_AsksOnceForTheRoot()
    {
        // App Start's Side-by-Side listing asks no more than QuickLoad's own did (ADR-0005)
        Settings.Sorting.FollowSystemSorting = true;
        Settings.Sorting.IncludeSubDirectories = true;
        var root = Path.Combine(_root, "Photos");
        Create("Photos/a.jpg", 1);
        var deep = Create("Photos/2023/b.jpg", 2);
        var fileManager = new FileManager();

        await ListingWith(new DirectoryOrders(fileManager)).AroundAsync(deep, root, ListingReuse.None,
            TestContext.Current.CancellationToken);

        Assert.Equal([root], fileManager.Asked);
    }

    [Fact]
    public async Task AroundAsync_Following_RootWithoutTheFile_AsksForTheRootThenTheFilesFolder()
    {
        // The one ask more than App Start made before: the root's listing lacks the file, so its own folder is listed
        Settings.Sorting.FollowSystemSorting = true;
        var root = Path.Combine(_root, "Photos");
        Create("Photos/a.jpg", 1);
        var deep = Create("Photos/2023/b.jpg", 2);
        var fileManager = new FileManager();

        await ListingWith(new DirectoryOrders(fileManager)).AroundAsync(deep, root, ListingReuse.None,
            TestContext.Current.CancellationToken);

        Assert.Equal([root, deep.DirectoryName!], fileManager.Asked);
    }

    [Fact]
    public async Task FolderAsync_NotFollowing_AsksNoFileManager()
    {
        var fileManager = new FileManager { Shown = { [_root] = new FileOrder(SortFilesBy.FileSize, false) } };
        Create("a.jpg", 1);

        var listing = await ListingWith(new DirectoryOrders(fileManager)).FolderAsync(_root, ListingReuse.None,
            TestContext.Current.CancellationToken);

        Assert.Null(listing.Followed);
        Assert.Empty(fileManager.Asked);
    }

    [Fact]
    public async Task FolderAsync_DateOrderNotFollowing_ListsByTheDatesTakenReadSoFar()
    {
        // b has the earliest date taken, though it was written last; c has none read, so its creation time stands in
        Settings.Sorting.SortPreference = (int)SortFilesBy.Date;
        Settings.Sorting.Ascending = true;
        var a = Create("a.jpg", 1);
        var b = Create("b.jpg", 3);
        Create("c.jpg", 2);
        var taken = new FakeDates { [a.Name] = new DateTime(2019, 6, 1), [b.Name] = new DateTime(2001, 1, 1) };
        var takenDates = new FileDates(taken);
        await takenDates.ReadAsync([a, b], TestContext.Current.CancellationToken);
        var listing = new DirectoryListing(new DirectoryOrders(), new FileDates(), takenDates, string.CompareOrdinal);

        var listed = await listing.FolderAsync(_root, ListingReuse.None, TestContext.Current.CancellationToken);

        Assert.Equal("b.jpg", listed.Files[0].Name);
    }

    // Shows the folders a test says, in the order it says, and records what it was asked
    private sealed class FileManager : IFolderOrderSource
    {
        public Dictionary<string, FileOrder> Shown { get; } = new(StringComparer.OrdinalIgnoreCase);
        public List<string> Asked { get; } = [];

        public FileOrder? OrderOf(string directory)
        {
            lock (Asked)
            {
                Asked.Add(directory);
            }

            return Shown.TryGetValue(directory, out var order) ? order : null;
        }
    }

    // The date a test gives a file by name, and none for the rest
    private sealed class FakeDates : Dictionary<string, DateTime>, IFileDateSource
    {
        public FakeDates() : base(StringComparer.OrdinalIgnoreCase) { }

        public DateTime? DateOf(string path) => TryGetValue(Path.GetFileName(path), out var date) ? date : null;
    }
}
