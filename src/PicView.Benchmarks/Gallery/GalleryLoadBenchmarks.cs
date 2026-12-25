using BenchmarkDotNet.Attributes;
using ImageMagick;
using PicView.Core.Config;
using PicView.Core.Gallery;
using PicView.Core.ImageDecoding;
using PicView.Core.IPlatform;
using PicView.Core.Localization;
using PicView.Core.Models;
using PicView.Core.Navigation;
using PicView.Core.Navigation.Interfaces;
using PicView.Core.Thumbnailing;
using PicView.Core.ViewModels;
using R3;

namespace PicView.Benchmarks.Gallery;

/// <summary>
/// Where a gallery load spends its allocations: building one item for each file, or the batches that read the files'
/// details afterwards. <see cref="Load"/> runs a whole load with the details reader replaced, so disk reads don't
/// drown the measurement; <see cref="ItemPerFile"/> is building one item, <see cref="LoadedItemPerFile"/> the same
/// with its details read, and <see cref="TextsPerFile"/> the texts its
/// tooltip adds; <see cref="DetailsPerFile"/> is one real details read, from the header, and <see cref="PingPerFile"/>
/// the ImageMagick ping it replaces, for scale.
/// </summary>
[MemoryDiagnoser]
public class GalleryLoadBenchmarks
{
    private static readonly GalleryFileDetails Details = new(200, 100);

    private static readonly SharedImageCache Cache =
        new(static file => new ImageModel { FileInfo = file });

    private string _directory = string.Empty;
    private FileInfo[] _files = [];
    private FileInfo? _image;
    private TabViewModel? _tab;

    [Params(100, 1000, 5000)]
    public int Files { get; set; }

    [GlobalSetup]
    public void Setup()
    {
        SetUpCore();

        _directory = Path.Combine(Path.GetTempPath(), "PicViewGalleryBenchmark_" + Guid.NewGuid());
        Directory.CreateDirectory(_directory);
        for (var i = 0; i < Files; i++)
        {
            File.WriteAllBytes(Path.Combine(_directory, $"{i:D5}.jpg"), []);
        }

        // Listed as the app lists a folder, so each file's size and date are read with the listing
        _files = new DirectoryInfo(_directory).GetFiles();
        Array.Sort(_files, static (a, b) => string.CompareOrdinal(a.Name, b.Name));

        var imagePath = Path.Combine(_directory, "image.jpg");
        using (var magick = new MagickImage(MagickColors.Red, 64, 64))
        {
            magick.Write(imagePath, MagickFormat.Jpeg);
        }
        _image = new FileInfo(imagePath);
    }

    [GlobalCleanup]
    public void Cleanup()
    {
        _tab?.Dispose();
        Directory.Delete(_directory, true);
    }

    [IterationSetup(Target = nameof(Load))]
    public void CreateTab()
    {
        _tab?.Dispose();
        _tab = CreateTab(Cache, _files[0]);
        _tab.GalleryCoordinator!.ReadDetails = static _ => Details;
        _tab.Gallery.Switcher.Start(true);
    }

    /// <summary>
    /// A tab that shows <paramref name="file"/>, with services that do nothing natively, for the benchmarks that need
    /// its iterator.
    /// </summary>
    internal static TabViewModel NewTab(SharedImageCache cache, FileInfo file)
    {
        SetUpCore();
        return CreateTab(cache, file);
    }

    private static void SetUpCore()
    {
        ObservableSystem.DefaultFrameProvider = new NoFrameProvider();
        SetDefaults();
        if (!TranslationManager.LoadLanguage("en"))
        {
            throw new InvalidOperationException("The English language file was not found");
        }
    }

    private static TabViewModel CreateTab(SharedImageCache cache, FileInfo file)
    {
        var tab = new TabViewModel(null!, new TabServices(cache, new Thumbnails(new NoThumbnailDecoder(), cache),
            new NoFileWatcher(), new NoImageModelLoader(), new OrdinalPlatform(),
            GlobalSettingsAccess.Active(new GlobalSettingsViewModel(new CoalescedSave(static () => ValueTask.FromResult(true))))))
        {
            Model = new ImageModel { FileInfo = file }
        };
        tab.Initialize();
        return tab;
    }

    /// <summary>
    /// A whole load from the files being listed to the state reaching Loaded: every item built and added, then every
    /// item's details read in batches outward from the middle.
    /// </summary>
    [Benchmark]
    public int Load()
    {
        var tab = _tab!;
        var gallery = tab.Gallery;
        tab.ImageIterator!.Initialize(_files, Files / 2);

        var deadline = Environment.TickCount64 + 30_000;
        while (gallery.LoadingState is not GalleryLoadingState.Loaded)
        {
            if (Environment.TickCount64 > deadline)
            {
                throw new TimeoutException($"The gallery did not load; state {gallery.LoadingState}");
            }
            Thread.Yield();
        }
        return gallery.GalleryItems.Count;
    }

    /// <summary>The file's name, size and date texts, which an item makes the first time its tooltip reads them.</summary>
    [Benchmark]
    public int TextsPerFile()
    {
        var item = new GalleryItemViewModel { FileInfo = _files[0] };
        return item.FileName.Length + item.FileSize.Length + item.FileDate.Length;
    }

    /// <summary>An item as a load builds it: its three bindable properties and no texts yet.</summary>
    [Benchmark]
    public GalleryItemViewModel ItemPerFile() => new() { FileInfo = _files[0] };

    /// <summary>An item once its load has read its details, as most stay: never shown, so no text is read.</summary>
    [Benchmark]
    public GalleryItemViewModel LoadedItemPerFile()
    {
        var item = new GalleryItemViewModel { FileInfo = _files[0] };
        item.SetDetails(Details);
        return item;
    }

    /// <summary>One real details read, of a small JPEG the OS has cached, so a lower bound on a read in the app.</summary>
    [Benchmark]
    public GalleryFileDetails? DetailsPerFile() => GalleryFileDetails.Read(_image!);

    /// <summary>The ImageMagick ping the details read made for every file before it read headers, for scale.</summary>
    [Benchmark]
    public ImageSize PingPerFile()
    {
        using var magick = new MagickImage();
        using var stream = new FileStream(_image!.FullName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite,
            bufferSize: 1);
        magick.Ping(stream);
        return new ImageSize(magick.Width, magick.Height);
    }

    private sealed class NoFrameProvider : FrameProvider
    {
        public override long GetFrameCount() => 0;
        public override void Register(IFrameRunnerWorkItem callback) => callback.MoveNext(0);
    }

    private sealed class NoThumbnailDecoder : IThumbnailDecoder
    {
        public object? GetReadyMade(FileInfo file, uint height) => null;
        public object? Decode(FileInfo file, uint height) => null;
        public object? DecodeWithoutReadyMade(FileInfo file, uint height) => null;
        public long SizeInBytes(object thumbnail) => 0;
        public object? ScaleDown(object image, uint height) => null;
    }

    private sealed class NoFileWatcher : IFileWatcherService
    {
        public void Watch(TabViewModel tab, string? directory = null) { }
        public void Unwatch(TabViewModel tab) { }
        public void RestartWatches() { }
    }

    private sealed class NoImageModelLoader : IImageModelLoader
    {
        public ValueTask<ImageModel> GetImageModelAsync(FileInfo file, CancellationToken ct) =>
            ValueTask.FromResult(new ImageModel { FileInfo = file });
    }

    private sealed class OrdinalPlatform : IPlatformSpecificService
    {
        public void SetTaskbarProgress(ulong progress, ulong maximum) { }
        public void StopTaskbarProgress() { }
        public void SetCursorPos(int x, int y) { }
        public int CompareStrings(string str1, string str2) => string.CompareOrdinal(str1, str2);
        public void OpenWith(string path) { }
        public void LocateOnDisk(string path) { }
        public void ShowFileProperties(string path) { }
        public Task SetAsWallpaper(string path, WallpaperStyle style) => Task.CompletedTask;
        public Task<bool> SetAsLockScreen(string path) => Task.FromResult(false);
        public Task<bool> ExtractWithLocalSoftwareAsync(string path, string tempDirectory) => Task.FromResult(false);
        public string DefaultJsonKeyMap() => "{}";
        public void InitiateFileAssociationService() { }
        public Task<bool> DeleteFile(string path, bool recycle) => Task.FromResult(false);
        public bool CanMoveToRecycleBin(string path) => false;
        public Task<bool> CutFile(string path) => Task.FromResult(false);

        public byte[]? GetShellThumbnail(string path, int width, int height, out int pixelWidth, out int pixelHeight)
        {
            pixelWidth = pixelHeight = 0;
            return null;
        }

        public byte[]? GetPixelsFromNativeImagingComponent(string path, out int pixelWidth, out int pixelHeight)
        {
            pixelWidth = pixelHeight = 0;
            return null;
        }
    }

    /*
    .NET 11 preview, X64 RyuJIT, short run (3 warm-ups, 8 iterations of 250 ms). Gen2 is per 1,000 operations.

    Before: ItemPerFile and LoadedItemPerFile, with every property made along with the item.

    | Method            | Files |     Mean |   Error | Gen2 | Allocated |
    |-------------------|------:|---------:|--------:|-----:|----------:|
    | ItemPerFile       |   100 | 14.84 ns | 0.27 ns |    - |     408 B |
    | LoadedItemPerFile |   100 | 21.83 ns | 0.47 ns |    - |     448 B |
    | ItemPerFile       |  1000 | 14.59 ns | 0.64 ns |    - |     408 B |
    | LoadedItemPerFile |  1000 | 22.76 ns | 1.47 ns |    - |     448 B |
    | ItemPerFile       |  5000 | 14.28 ns | 0.30 ns |    - |     408 B |
    | LoadedItemPerFile |  5000 | 23.74 ns | 2.35 ns |    - |     448 B |

    After: the image size and motion photo properties made when first read.

    | Method            | Files |    Mean |   Error | Gen2 | Allocated |
    |-------------------|------:|--------:|--------:|-----:|----------:|
    | ItemPerFile       |   100 | 7.53 ns | 0.31 ns |    - |     208 B |
    | LoadedItemPerFile |   100 | 8.52 ns | 0.16 ns |    - |     208 B |
    | ItemPerFile       |  1000 | 8.07 ns | 1.01 ns |    - |     208 B |
    | LoadedItemPerFile |  1000 | 8.53 ns | 0.17 ns |    - |     208 B |
    | ItemPerFile       |  5000 | 7.15 ns | 0.25 ns |    - |     208 B |
    | LoadedItemPerFile |  5000 | 8.59 ns | 0.57 ns |    - |     208 B |

     */
}
