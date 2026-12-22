using System.Globalization;
using ImageMagick;
using PicView.Core.BatchResize;
using PicView.Core.DebugTools;
using PicView.Core.Extensions;
using PicView.Core.FileHandling;
using PicView.Core.ImageDecoding;
using PicView.Core.Localization;
using PicView.Core.Models;
using PicView.Core.Saving;
using PicView.Core.Svg;
using PicView.Core.ToolWindows;
using R3;

namespace PicView.Core.ViewModels;

public class ResizeImageViewModel : IDisposable
{
    private double _aspectRatio;
    private DisposableBag _disposables;
    private bool _isInternalChange;
    private string? _lastTempFilePath;

    // How long the output size waits for the settings and image to settle before it encodes a trial file
    private static readonly TimeSpan OutputFileSizeDelay = TimeSpan.FromMilliseconds(500);

    // Asks for the output size again when nothing it reads has changed, as a new image of the same size
    private readonly Subject<Unit> _outputFileSizeRequested = new();

    // Cancelled by every request, so an output size that is still being worked out is dropped for the newer one
    private CancellationTokenSource _outputFileSizeCts = new();

    public BindableReactiveProperty<uint> OriginalPixelWidth { get; } = new();
    public BindableReactiveProperty<uint> OriginalPixelHeight { get; } = new();
    public BindableReactiveProperty<string> OriginalFileSize { get; } = new();
    public BindableReactiveProperty<string> DesiredPixelWidth { get; } = new();
    public BindableReactiveProperty<string> DesiredPixelHeight { get; } = new();
    public BindableReactiveProperty<string> OutputFileSize { get; } = new();
    public BindableReactiveProperty<double> Quality { get; } = new(90);
    public BindableReactiveProperty<bool> IsQualityEnabled { get; } = new(true);
    public BindableReactiveProperty<int> SelectedConversionIndex { get; } = new(0);
    public BindableReactiveProperty<bool> IsKeepingAspectRatio { get; } = new(true);
    public BindableReactiveProperty<bool> IsLoading { get; } = new();
    public BindableReactiveProperty<bool> ShowReset { get; } = new();

    /// <summary>
    /// Whether the size is asked for as a percentage of the image's, in <see cref="PercentWidth"/> and
    /// <see cref="PercentHeight"/>. The pixels follow, so a save and the output size always use the pixels.
    /// </summary>
    public BindableReactiveProperty<bool> IsPercentage { get; } = new();

    /// <summary>
    /// Whether a save keeps the image's size and only converts it: no resize, and the encoder's own quality. Width,
    /// Height and Quality are set aside while it is on, and the output shows the image's own pixels.
    /// </summary>
    public BindableReactiveProperty<bool> IsNoResize { get; } = new();

    public BindableReactiveProperty<string> PercentWidth { get; } = new("100", StringComparer.Ordinal);
    public BindableReactiveProperty<string> PercentHeight { get; } = new("100", StringComparer.Ordinal);

    /// <summary>The image's file type, as "JPG"; empty for an image that is not a file.</summary>
    public BindableReactiveProperty<string> OriginalExtension { get; } = new(string.Empty, StringComparer.Ordinal);

    /// <summary>The file type a save writes: the image's own, or the one it is converted to.</summary>
    public BindableReactiveProperty<string> OutputExtension { get; } = new(string.Empty, StringComparer.Ordinal);

    /// <summary>
    /// Whether the file type picked can be saved. An SVG that states no size cannot be resized as an SVG, only in another
    /// format.
    /// </summary>
    public BindableReactiveProperty<bool> CanSave { get; } = new(true);

    /// <summary>
    /// Whether <see cref="IsRemovingMetadata"/> and <see cref="Compression"/> are applied. They are for pixels, so a save
    /// that writes an SVG goes without them; what was picked is kept for another format.
    /// </summary>
    public BindableReactiveProperty<bool> AreEncodeOptionsEnabled { get; } = new(true);

    /// <summary>Whether a save removes the image metadata from the file it wrote, as Image Info's command does.</summary>
    public BindableReactiveProperty<bool> IsRemovingMetadata { get; } = new();

    /// <summary>
    /// Where the tool is shown: in its own window, floating over the Main Window, or docked at a side of it. Set by the
    /// menu to move the tool, and kept in step by the tool when it moves on its own, as when it is dragged to a side.
    /// </summary>
    public BindableReactiveProperty<ToolWindowState> State { get; } = new(ToolWindowState.Windowed);

    /// <summary>
    /// Whether the tool may dock at the left: the side is free, or already its own. The menu disables a side another
    /// Tool Window holds. Kept in step by the tool while it is open.
    /// </summary>
    public BindableReactiveProperty<bool> CanDockLeft { get; } = new(true);

    /// <inheritdoc cref="CanDockLeft"/>
    public BindableReactiveProperty<bool> CanDockRight { get; } = new(true);

    /// <summary>How a save compresses the file it wrote, as Batch Resize does.</summary>
    public BindableReactiveProperty<CompressionMode> Compression { get; } = new(CompressionMode.None);

    public IReadOnlyList<Choice<CompressionMode>> CompressionChoices { get; } =
    [
        new(CompressionMode.None, TranslationManager.Translation.None ?? string.Empty),
        new(CompressionMode.Lossless, TranslationManager.Translation.Lossless ?? string.Empty),
        new(CompressionMode.Lossy, TranslationManager.Translation.Lossy ?? string.Empty)
    ];

    public Action? CloseAction { get; set; }
    public Func<string, string, ValueTask<string?>>? PickFileAction { get; set; }

    /// <summary>Shows the user a message, such as that the name a conversion needs is taken.</summary>
    public Action<string>? ShowMessageAction { get; set; }

    private MainWindowViewModel? _mainVm;

    public void Initialize(MainWindowViewModel mainVm)
    {
        _mainVm = mainVm;

        Observable.EveryValueChanged(_mainVm.WindowTabs.ActiveTab.Value, tab => tab.Model, CancellationToken.None)
            .Subscribe(UpdateFromImageChange, 
                DebugHelper.LogError(nameof(ResizeImageViewModel), nameof(AdjustAspectRatioCore)))
            .AddTo(ref _disposables);

        DesiredPixelWidth.Subscribe(this, static (_, self) =>
        {
            self.AdjustAspectRatio(isWidth: true);
        }, DebugHelper.LogError<ResizeImageViewModel>(nameof(ResizeImageViewModel), nameof(AdjustAspectRatioCore)))
        .AddTo(ref _disposables);

        DesiredPixelHeight.Subscribe(this, static (_, self) =>
        {
            self.AdjustAspectRatio(isWidth: false);
        }, DebugHelper.LogError<ResizeImageViewModel>(nameof(ResizeImageViewModel), nameof(AdjustAspectRatioCore)))
        .AddTo(ref _disposables);

        PercentWidth.Subscribe(this, static (_, self) => self.ApplyPercentage(isWidth: true),
                DebugHelper.LogError<ResizeImageViewModel>(nameof(ResizeImageViewModel), nameof(ApplyPercentage)))
            .AddTo(ref _disposables);

        PercentHeight.Subscribe(this, static (_, self) => self.ApplyPercentage(isWidth: false),
                DebugHelper.LogError<ResizeImageViewModel>(nameof(ResizeImageViewModel), nameof(ApplyPercentage)))
            .AddTo(ref _disposables);

        // The percentages start from the pixels asked for so far
        IsPercentage.Where(static isPercentage => isPercentage).Subscribe(this,
                static (_, self) => self.SyncPercentagesFromPixels(),
                DebugHelper.LogError<ResizeImageViewModel>(
                    nameof(ResizeImageViewModel), nameof(SyncPercentagesFromPixels)))
            .AddTo(ref _disposables);

        // Not resizing, the output is the image's own size
        IsNoResize.Where(static isNoResize => isNoResize).Subscribe(this, static (_, self) => self.KeepOriginalSize(),
                DebugHelper.LogError<ResizeImageViewModel>(nameof(ResizeImageViewModel), nameof(KeepOriginalSize)))
            .AddTo(ref _disposables);

        SelectedConversionIndex.Subscribe(this, static (_, self) =>
        {
            self.UpdateOutputExtension();
            self.ReAdjustQualitySliderFromConversion();
        }, DebugHelper.LogError<ResizeImageViewModel>(
            nameof(ResizeImageViewModel), nameof(ReAdjustQualitySliderFromConversion)))
        .AddTo(ref _disposables);

        Quality.Subscribe(this, static (_, self) => self.ShowReset.Value = true,
                DebugHelper.LogError<ResizeImageViewModel>(nameof(ResizeImageViewModel), nameof(Quality)))
            .AddTo(ref _disposables);

        // Skip the current value, so only a change the user makes shows Reset
        IsRemovingMetadata.Skip(1).Subscribe(this, static (_, self) => self.ShowReset.Value = true,
                DebugHelper.LogError<ResizeImageViewModel>(nameof(ResizeImageViewModel), nameof(IsRemovingMetadata)))
            .AddTo(ref _disposables);

        Compression.Skip(1).Subscribe(this, static (_, self) => self.ShowReset.Value = true,
                DebugHelper.LogError<ResizeImageViewModel>(nameof(ResizeImageViewModel), nameof(Compression)))
            .AddTo(ref _disposables);

        Observable.Merge(
            DesiredPixelWidth.Select(_ => Unit.Default),
            DesiredPixelHeight.Select(_ => Unit.Default),
            Quality.Select(_ => Unit.Default),
            SelectedConversionIndex.Select(_ => Unit.Default),
            IsNoResize.Select(_ => Unit.Default),
            _outputFileSizeRequested
        )
        .Do(_ => CancelOutputFileSize())
        .Debounce(OutputFileSizeDelay)
        .SubscribeAwait(this, static async (_, self, _) =>
        {
            // The source made by the last request, which the debounce let through
            var token = Volatile.Read(ref self._outputFileSizeCts).Token;
            await self.UpdateOutputFileSizeAsync(token).ConfigureAwait(false);
        }, DebugHelper.LogError<ResizeImageViewModel>(nameof(ResizeImageViewModel), nameof(UpdateOutputFileSizeAsync)))
        .AddTo(ref _disposables);
    }

    // Stops the output size being worked out, if it is, and starts a new source for the next one. The old source is
    // not disposed, as the work it cancels may still be reading its token
    private void CancelOutputFileSize()
    {
        var previous = Interlocked.Exchange(ref _outputFileSizeCts, new CancellationTokenSource());
        previous.Cancel();
    }

    private void UpdateFromImageChange(ImageModel? model)
    {
        if (model is null)
        {
            return;
        }

        // The last image's output size is wrong for this one, so it is blank until the new one is worked out
        CancelOutputFileSize();
        OutputFileSize.Value = string.Empty;

        OriginalPixelWidth.Value = _mainVm.WindowTabs.ActiveTab.CurrentValue.Model.PixelWidth;
        OriginalPixelHeight.Value = _mainVm.WindowTabs.ActiveTab.CurrentValue.Model.PixelHeight;
        
        _aspectRatio = (double)OriginalPixelWidth.Value / OriginalPixelHeight.Value;
            
        DesiredPixelWidth.Value = model.PixelWidth.ToString();
        DesiredPixelHeight.Value = model.PixelHeight.ToString();
        SyncPercentagesFromPixels();

        OriginalExtension.Value = ToFileType(model.FileInfo?.Extension);
        UpdateOutputExtension();

        var tab = _mainVm.WindowTabs.ActiveTab.CurrentValue;
        if (tab.FileInfo.CurrentValue != null)
        {
            UpdateQualitySliderState(tab.FileInfo.CurrentValue);
        }

        if (model.FileInfo != null && File.Exists(model.FileInfo.FullName))
        {
            OriginalFileSize.Value = model.FileInfo.Length.GetReadableFileSize();
        }
        else if (model.FileInfo != null)
        {
            try
            {
                OriginalFileSize.Value = model.FileInfo.Length.GetReadableFileSize();
            }
            catch
            {
                OriginalFileSize.Value = string.Empty;
            }
        }
        else
        {
            OriginalFileSize.Value = string.Empty;
        }

        _outputFileSizeRequested.OnNext(Unit.Default);
    }

    // Sets the pixels from a percentage typed in; linked, the other side takes the same percentage
    private void ApplyPercentage(bool isWidth)
    {
        if (_isInternalChange || _mainVm?.WindowTabs.ActiveTab.CurrentValue?.Model is not { } model ||
            !TryParsePercentage(isWidth ? PercentWidth.Value : PercentHeight.Value, out var percentage))
        {
            return;
        }

        _isInternalChange = true;
        try
        {
            if (isWidth || IsKeepingAspectRatio.Value)
            {
                DesiredPixelWidth.Value = PixelsAt(model.PixelWidth, percentage).ToString(CultureInfo.InvariantCulture);
            }

            if (!isWidth || IsKeepingAspectRatio.Value)
            {
                DesiredPixelHeight.Value = PixelsAt(model.PixelHeight, percentage).ToString(CultureInfo.InvariantCulture);
            }

            if (IsKeepingAspectRatio.Value)
            {
                var other = isWidth ? PercentHeight : PercentWidth;
                other.Value = isWidth ? PercentWidth.Value : PercentHeight.Value;
            }
        }
        finally
        {
            _isInternalChange = false;
        }

        ShowReset.Value = true;
    }

    // Asks for the image's own pixels, as a save that does not resize writes them
    private void KeepOriginalSize()
    {
        var wasInternal = _isInternalChange;
        _isInternalChange = true;
        try
        {
            DesiredPixelWidth.Value = OriginalPixelWidth.Value.ToString(CultureInfo.InvariantCulture);
            DesiredPixelHeight.Value = OriginalPixelHeight.Value.ToString(CultureInfo.InvariantCulture);
        }
        finally
        {
            _isInternalChange = wasInternal;
        }

        SyncPercentagesFromPixels();
    }

    // Sets the percentages from the pixels asked for, as a share of the image's
    private void SyncPercentagesFromPixels()
    {
        if (_mainVm?.WindowTabs.ActiveTab.CurrentValue?.Model is not { } model)
        {
            return;
        }

        var wasInternal = _isInternalChange;
        _isInternalChange = true;
        try
        {
            if (TryGetPercentageOf(DesiredPixelWidth.Value, model.PixelWidth, out var width))
            {
                PercentWidth.Value = width;
            }

            if (TryGetPercentageOf(DesiredPixelHeight.Value, model.PixelHeight, out var height))
            {
                PercentHeight.Value = height;
            }
        }
        finally
        {
            _isInternalChange = wasInternal;
        }
    }

    /// <summary>
    /// Reads a percentage as typed, with or without a "%". False for one that is not above 0.
    /// </summary>
    public static bool TryParsePercentage(string? text, out double percentage)
    {
        var trimmed = text.AsSpan().Trim().TrimEnd('%').TrimEnd();
        return (double.TryParse(trimmed, NumberStyles.Float, CultureInfo.CurrentCulture, out percentage) ||
                double.TryParse(trimmed, NumberStyles.Float, CultureInfo.InvariantCulture, out percentage)) &&
               percentage > 0 && double.IsFinite(percentage);
    }

    /// <summary>
    /// The pixels <paramref name="percentage"/> of <paramref name="pixels"/> takes, at least 1.
    /// </summary>
    public static uint PixelsAt(uint pixels, double percentage) =>
        (uint)Math.Clamp(Math.Round(pixels * percentage / 100, MidpointRounding.AwayFromZero), 1, uint.MaxValue);

    private static bool TryGetPercentageOf(string? text, uint pixels, out string percentage)
    {
        percentage = string.Empty;
        if (pixels is 0 || !uint.TryParse(text, CultureInfo.InvariantCulture, out var asked))
        {
            return false;
        }

        percentage = Math.Round(asked * 100d / pixels, 2).ToString("0.##", CultureInfo.CurrentCulture);
        return true;
    }

    private void UpdateOutputExtension()
    {
        OutputExtension.Value = SelectedConversionIndex.Value is 0
            ? OriginalExtension.Value
            : ToFileType(GetExtensionFromSelectedItem());

        var isSvg = SvgFileReader.HasSvgExtension("." + OutputExtension.Value);
        AreEncodeOptionsEnabled.Value = !isSvg;
        CanSave.Value = !isSvg || _mainVm?.WindowTabs.ActiveTab.CurrentValue?.Model.IsSvgWithoutSize is not true;
    }

    // ".jpg" as "JPG"
    private static string ToFileType(string? extension) =>
        string.IsNullOrEmpty(extension) ? string.Empty : extension.TrimStart('.').ToUpperInvariant();

    private void ReAdjustQualitySliderFromConversion()
    {
        var tab = _mainVm.WindowTabs.ActiveTab.CurrentValue;
        if (tab?.FileInfo.CurrentValue != null)
        {
            UpdateQualitySliderState(tab.FileInfo.CurrentValue);
        }
        ShowReset.Value = true;
    }

    private void AdjustAspectRatio(bool isWidth)
    {
        if (_isInternalChange)
        {
            return;
        }
        if (IsKeepingAspectRatio.Value)
        {
            _isInternalChange = true;
            AdjustAspectRatioCore(isWidth);
            _isInternalChange = false;
        }
        ShowReset.Value = true;
    }

    private void AdjustAspectRatioCore(bool isWidth)
    {
        var text = isWidth ? DesiredPixelWidth.Value : DesiredPixelHeight.Value;
        var percentage = text.GetPercentage();

        var tab = _mainVm.WindowTabs.ActiveTab.CurrentValue;
        if (tab == null) return;

        var pixelWidth = tab.Model.PixelWidth;
        var pixelHeight = tab.Model.PixelHeight;

        if (percentage > 0)
        {
            var newWidth = (uint)Math.Clamp(pixelWidth * (percentage / 100), uint.MinValue, uint.MaxValue);
            var newHeight = (uint)Math.Clamp(pixelHeight * (percentage / 100), uint.MinValue, uint.MaxValue);

            DesiredPixelWidth.Value = newWidth.ToString();
            DesiredPixelHeight.Value = newHeight.ToString();
        }
        else
        {
            if (isWidth)
            {
                if (!uint.TryParse(DesiredPixelWidth.Value, out var width))
                {
                    return;
                }

                var newHeight = (uint)Math.Clamp(Math.Round(width / _aspectRatio, MidpointRounding.ToEven), uint.MinValue, uint.MaxValue);
                DesiredPixelHeight.Value = newHeight.ToString();
            }
            else
            {
                if (!uint.TryParse(DesiredPixelHeight.Value, out var height))
                {
                    return;
                }

                var newWidth = (uint)Math.Clamp(Math.Round(height * _aspectRatio, MidpointRounding.ToEven), uint.MinValue, uint.MaxValue);
                DesiredPixelWidth.Value = newWidth.ToString();
            }
        }
    }

    public void UpdateQualitySliderState(FileInfo fileInfo)
    {
        try
        {
            if (IsConversionToQualityFormat())
            {
                IsQualityEnabled.Value = true;
                Quality.Value = 75;
            }
            else if (IsOriginalFileQualityFormat(fileInfo.Extension))
            {
                IsQualityEnabled.Value = true;
                Quality.Value = ImageAnalyzer.GetCompressionQuality(fileInfo.FullName);
            }
            else
            {
                IsQualityEnabled.Value = false;
            }
        }
        catch (Exception e)
        {
            DebugHelper.LogDebug(nameof(ResizeImageViewModel), nameof(UpdateQualitySliderState), e);
        }
    }

    private bool IsConversionToQualityFormat() => SelectedConversionIndex.Value is 1 or 2;

    private static bool IsOriginalFileQualityFormat(string ext)
        => ext.Equals(".jpg", StringComparison.OrdinalIgnoreCase)
           || ext.Equals(".jpeg", StringComparison.OrdinalIgnoreCase)
           || ext.Equals(".png", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Saves the resized image over the tab's file, or in its place when another format is chosen; asks where to save
    /// an image that is not a file. A name the conversion needs that is taken is shown, and the dialog stays open.
    /// </summary>
    public async Task SaveImage()
    {
        // The tab the dialog resizes, kept for the whole save even if another tab becomes active meanwhile
        var tab = _mainVm.WindowTabs.ActiveTab.CurrentValue;
        if (!TryGetSize(out var w, out var h))
        {
            return;
        }

        var fileInfo = tab.FileInfo.CurrentValue;
        if (fileInfo is null)
        {
            // A Single Image has no file to write over
            await SaveImageAsCore(tab, w, h).ConfigureAwait(false);
            return;
        }

        var original = fileInfo.FullName;
        var path = original;
        var ext = GetSelectedFileExtension(fileInfo.Extension, ref path);
        WriteDestination destination = string.Equals(ext, fileInfo.Extension, StringComparison.OrdinalIgnoreCase)
            ? new WriteDestination.OverItself()
            : new WriteDestination.Replace(Path.ChangeExtension(original, ext));

        var result = await WriteAsync(tab, w, h, ext, path, destination).ConfigureAwait(false);
        if (result.Outcome is WriteOutcome.NameTaken && destination is WriteDestination.Replace replace)
        {
            ShowMessageAction?.Invoke(TranslationManager.Translation.FileAlreadyExists + Environment.NewLine +
                                      Path.GetFileName(replace.NewPath));
            return;
        }

        if (ShowIfFailed(result))
        {
            return;
        }

        CloseAction?.Invoke();
    }

    /// <summary>
    /// Asks where to save the resized image, then saves a copy there; the Shown File itself when it is picked.
    /// </summary>
    public async Task SaveImageAs()
    {
        var tab = _mainVm.WindowTabs.ActiveTab.CurrentValue;
        if (TryGetSize(out var w, out var h))
        {
            await SaveImageAsCore(tab, w, h).ConfigureAwait(false);
        }
    }

    private async Task SaveImageAsCore(TabViewModel tab, uint w, uint h)
    {
        if (PickFileAction is null)
        {
            return;
        }

        var fileInfo = tab.FileInfo.CurrentValue;
        var suggested = fileInfo?.FullName ?? "PicView" + PngExtension;
        var ext = GetSelectedFileExtension(fileInfo?.Extension ?? PngExtension, ref suggested);

        var picked = await PickFileAction(suggested, ext).ConfigureAwait(false);
        if (string.IsNullOrWhiteSpace(picked))
        {
            return;
        }

        var destination = Path.ChangeExtension(picked, ext);
        // A copy onto the Shown File is written over itself by the save module
        var result = await WriteAsync(tab, w, h, ext, destination, new WriteDestination.Copy(destination))
            .ConfigureAwait(false);
        if (!ShowIfFailed(result))
        {
            CloseAction?.Invoke();
        }
    }

    // The size asked for; a side that is not a number is 0, which keeps the aspect from the other. False when neither
    // side has a size, as a resize to nothing would only encode the image again. Not resizing, both are 0, which the
    // save module writes at the image's own size
    private bool TryGetSize(out uint w, out uint h)
    {
        if (IsNoResize.Value)
        {
            w = h = 0;
            return true;
        }

        w = uint.TryParse(DesiredPixelWidth.CurrentValue, CultureInfo.InvariantCulture, out var width) ? width : 0;
        h = uint.TryParse(DesiredPixelHeight.CurrentValue, CultureInfo.InvariantCulture, out var height) ? height : 0;
        return w > 0 || h > 0;
    }

    // Writes the tab's Save Source, turned and flipped as it shows, resized to w x h
    private async Task<WriteResult> WriteAsync(TabViewModel tab, uint w, uint h, string ext, string path,
        WriteDestination destination)
    {
        IsLoading.Value = true;
        try
        {
            // The options are written in the same encode, so the file is written once and shown as it ends up
            var isSvg = SvgFileReader.HasSvgExtension(ext);
            var edits = new WriteEdits(Width: w, Height: h, Quality: GetQualityValue(ext, path),
                StripMetadata: !isSvg && IsRemovingMetadata.Value,
                Compression: isSvg ? CompressionMode.None : Compression.Value,
                IgnoreAspectRatio: !IsKeepingAspectRatio.CurrentValue);
            return await _mainVm.Core.Writer
                .WriteAsync(tab, new ShownFileWrite(WriteSource.SaveSource, edits, destination))
                .ConfigureAwait(false);
        }
        finally
        {
            IsLoading.Value = false;
        }
    }

    // Tells the user a save that failed or was refused, as the file was left as it was, and keeps the dialog open to try
    // again
    private bool ShowIfFailed(WriteResult result)
    {
        if (result.Outcome is not (WriteOutcome.Failed or WriteOutcome.SvgHasNoSize or WriteOutcome.SvgNotRasterized))
        {
            return false;
        }

        ShowMessageAction?.Invoke((result.Outcome is WriteOutcome.SvgHasNoSize
            ? TranslationManager.Translation.SvgWithoutSizeNotSaved
            : TranslationManager.Translation.UnexpectedError) ?? string.Empty);
        return true;
    }

    private const string PngExtension = ".png";

    private string GetSelectedFileExtension(FileInfo fileInfo, ref string destination) =>
        GetSelectedFileExtension(fileInfo.Extension, ref destination);

    private string GetSelectedFileExtension(string originalExtension, ref string destination)
    {
        var ext = originalExtension;
        if (SelectedConversionIndex.Value == 0)
        {
            return ext;
        }

        ext = GetExtensionFromSelectedItem() ?? ext;
        destination = Path.ChangeExtension(destination, ext);
        return ext;
    }

    private string? GetExtensionFromSelectedItem()
    {
        return SelectedConversionIndex.Value switch
        {
            1 => ".png",
            2 => ".jpg",
            3 => ".webp",
            4 => ".avif",
            5 => ".heic",
            6 => ".jxl",
            _ => null
        };
    }

    private uint? GetQualityValue(string ext, string destination)
    {
        if (!IsNoResize.Value && IsQualityEnabled.Value && (
                ext.Equals(".jpg", StringComparison.OrdinalIgnoreCase) ||
                Path.GetExtension(destination).Equals(".jpg", StringComparison.OrdinalIgnoreCase) ||
                Path.GetExtension(destination).Equals(".jpeg", StringComparison.OrdinalIgnoreCase)))
        {
            return (uint)Quality.Value;
        }

        return null;
    }

    public void ResetSettings()
    {
        var tab = _mainVm.WindowTabs.ActiveTab.CurrentValue;
        var fileInfo = tab.FileInfo.CurrentValue;

        _isInternalChange = true;
        DesiredPixelWidth.Value = OriginalPixelWidth.Value.ToString();
        DesiredPixelHeight.Value = OriginalPixelHeight.Value.ToString();
        _isInternalChange = false;

        if (fileInfo != null)
        {
            if (IsOriginalFileQualityFormat(fileInfo.Extension))
            {
                IsQualityEnabled.Value = true;
                Quality.Value = ImageAnalyzer.GetCompressionQuality(fileInfo.FullName);
            }
            else
            {
                IsQualityEnabled.Value = false;
            }
        }

        SelectedConversionIndex.Value = 0;
        IsKeepingAspectRatio.Value = true;
        IsRemovingMetadata.Value = false;
        Compression.Value = CompressionMode.None;
        SyncPercentagesFromPixels();
        ShowReset.Value = false;

        _outputFileSizeRequested.OnNext(Unit.Default);
    }

    /// <summary>
    /// Encodes a trial file with the current settings and shows its size in <see cref="OutputFileSize"/>. A cancelled
    /// one leaves the size as it is.
    /// </summary>
    public async Task UpdateOutputFileSizeAsync(CancellationToken cancellationToken = default)
    {
        if (cancellationToken.IsCancellationRequested)
        {
            return;
        }

        var tab = _mainVm.WindowTabs.ActiveTab.CurrentValue;

        var fileInfo = tab.FileInfo.CurrentValue ?? tab.Model?.FileInfo;
        if (fileInfo is null || !File.Exists(fileInfo.FullName) ||
            !uint.TryParse(DesiredPixelWidth.Value, CultureInfo.InvariantCulture, out var w) || w == 0 ||
            !uint.TryParse(DesiredPixelHeight.Value, CultureInfo.InvariantCulture, out var h) || h == 0)
        {
            OutputFileSize.Value = string.Empty;
            return;
        }

        var orientation = tab.Orientation.Current.CurrentValue;
        var isFlipped = orientation.IsFlipped;
        var rotationAngle = orientation.Degrees;

        var dummyDest = fileInfo.FullName;
        var ext = GetSelectedFileExtension(fileInfo, ref dummyDest);

        var tempFilePath = TempFileManager.GetNewTempFilePath($"temp_resize_{Guid.NewGuid():N}{ext}");

        try
        {
            var quality = GetQualityValue(ext, tempFilePath);

            using var magickImage = new MagickImage();
            await magickImage.ReadAsync(fileInfo, cancellationToken).ConfigureAwait(false);
            if (quality is not null)
            {
                magickImage.Quality = quality.Value;
            }

            // Turn, then mirror, as the view does
            if (rotationAngle != 0)
            {
                magickImage.Rotate(rotationAngle);
            }

            if (isFlipped)
            {
                magickImage.Flop();
            }

            if (!IsNoResize.Value)
            {
                magickImage.Resize(new MagickGeometry(w, h) { IgnoreAspectRatio = !IsKeepingAspectRatio.CurrentValue });
            }

            cancellationToken.ThrowIfCancellationRequested();
            await magickImage.WriteAsync(tempFilePath, cancellationToken).ConfigureAwait(false);

            var tempFileInfo = new FileInfo(tempFilePath);
            if (tempFileInfo.Exists && !cancellationToken.IsCancellationRequested)
            {
                OutputFileSize.Value = tempFileInfo.Length.GetReadableFileSize();
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // A newer image or setting asked for the output size again
        }
        catch (Exception e)
        {
            DebugHelper.LogDebug(nameof(ResizeImageViewModel), nameof(UpdateOutputFileSizeAsync), e);
        }
        finally
        {
            CleanupTempFile(_lastTempFilePath);
            _lastTempFilePath = tempFilePath;
        }
    }

    private static void CleanupTempFile(string? path)
    {
        if (string.IsNullOrEmpty(path))
        {
            return;
        }

        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }

            var dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir) && Directory.Exists(dir))
            {
                Directory.Delete(dir, true);
            }
        }
        catch
        {
            // Ignore cleanup exceptions
        }
    }

    public void ToggleAspectRatio()
    {
        IsKeepingAspectRatio.Value = !IsKeepingAspectRatio.Value;

        if (IsKeepingAspectRatio.Value)
        {
            // Linked again, the height follows the width; in percentages, the width's percentage
            if (IsPercentage.Value)
            {
                ApplyPercentage(isWidth: true);
            }
            else
            {
                _isInternalChange = true;
                AdjustAspectRatioCore(isWidth: true);
                _isInternalChange = false;
            }
        }

        ShowReset.Value = true;
    }

    public void Dispose()
    {
        _disposables.Dispose();
        _outputFileSizeCts.Cancel();
        _outputFileSizeRequested.Dispose();
        DesiredPixelWidth.Dispose();
        DesiredPixelHeight.Dispose();
        Quality.Dispose();
        IsQualityEnabled.Dispose();
        SelectedConversionIndex.Dispose();
        IsKeepingAspectRatio.Dispose();
        IsLoading.Dispose();
        ShowReset.Dispose();
        OutputFileSize.Dispose();
        OriginalFileSize.Dispose();
        OriginalPixelWidth.Dispose();
        OriginalPixelHeight.Dispose();
        IsPercentage.Dispose();
        IsNoResize.Dispose();
        PercentWidth.Dispose();
        PercentHeight.Dispose();
        OriginalExtension.Dispose();
        OutputExtension.Dispose();
        IsRemovingMetadata.Dispose();
        CanSave.Dispose();
        AreEncodeOptionsEnabled.Dispose();
        Compression.Dispose();
        State.Dispose();
        CanDockLeft.Dispose();
        CanDockRight.Dispose();

        CleanupTempFile(_lastTempFilePath);
        _lastTempFilePath = null;

        GC.SuppressFinalize(this);
    }
}
