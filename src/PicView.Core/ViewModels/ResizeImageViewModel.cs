using System.Globalization;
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
    private readonly ShownFileWriter _writer;
    private readonly Func<string, string, Task<string?>> _pickFile;
    private readonly Action<string> _showMessage;
    private readonly Action _close;

    // The tab the fields are for, and the image it showed when they were set. A save writes this tab, so the size saved
    // is always the one shown for it
    private TabViewModel? _tab;
    private ImageModel? _model;

    private double _aspectRatio;
    private DisposableBag _disposables;
    private bool _isInternalChange;

    // Set and read on the UI thread, where a save that ran meanwhile carries on
    private bool _isDisposed;

    // How long the Size Estimate waits for the settings and image to settle before it is worked out
    private static readonly TimeSpan EstimateDelay = TimeSpan.FromMilliseconds(500);

    // Asks for the Size Estimate again when no setting has changed, as for another image of the same size
    private readonly Subject<Unit> _estimateRequested = new();

    // Held to show a Size Estimate or to blank it, so one that ends late never lands beside newer settings
    private readonly Lock _estimateLock = new();

    // Cancelled by whatever makes the Size Estimate being worked out the wrong one
    private CancellationTokenSource _estimateCts = new();

    public BindableReactiveProperty<uint> OriginalPixelWidth { get; } = new();
    public BindableReactiveProperty<uint> OriginalPixelHeight { get; } = new();
    public BindableReactiveProperty<string> OriginalFileSize { get; } = new();
    public BindableReactiveProperty<string> DesiredPixelWidth { get; } = new();
    public BindableReactiveProperty<string> DesiredPixelHeight { get; } = new();

    /// <summary>
    /// The Size Estimate: the size of the file a save would write with the settings as they are. Empty until it has been
    /// worked out, and when there is nothing to save.
    /// </summary>
    public BindableReactiveProperty<string> OutputFileSize { get; } = new(string.Empty);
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
    /// Whether the tab shows an image and the file type picked can be saved. An SVG that states no size cannot be resized
    /// as an SVG, only in another format.
    /// </summary>
    public BindableReactiveProperty<bool> CanSave { get; } = new();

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

    /// <param name="shownTab">The tab whose image is resized: the active one, again each time what it shows changes. On
    /// the UI thread, as the view binds to what follows it.</param>
    /// <param name="effectsChanged">Emits each time the Effects Render a save would write changes, on any thread.</param>
    /// <param name="writer">Writes the image a tab shows, and estimates its size.</param>
    /// <param name="pickFile">Asks the user where to save, given the suggested path and the file extension; null when
    /// cancelled.</param>
    /// <param name="showMessage">Shows the user a message, such as that the name a conversion needs is taken.</param>
    /// <param name="close">Closes the tool.</param>
    public ResizeImageViewModel(Observable<TabViewModel> shownTab, Observable<Unit> effectsChanged,
        ShownFileWriter writer, Func<string, string, Task<string?>> pickFile, Action<string> showMessage, Action close)
    {
        _writer = writer;
        _pickFile = pickFile;
        _showMessage = showMessage;
        _close = close;

        // Skip the current values, so only a change is acted on
        DesiredPixelWidth.Skip(1).Subscribe(this, static (_, self) =>
        {
            self.AdjustAspectRatio(isWidth: true);
        }, DebugHelper.LogError<ResizeImageViewModel>(nameof(ResizeImageViewModel), nameof(AdjustAspectRatioCore)))
        .AddTo(ref _disposables);

        DesiredPixelHeight.Skip(1).Subscribe(this, static (_, self) =>
        {
            self.AdjustAspectRatio(isWidth: false);
        }, DebugHelper.LogError<ResizeImageViewModel>(nameof(ResizeImageViewModel), nameof(AdjustAspectRatioCore)))
        .AddTo(ref _disposables);

        PercentWidth.Skip(1).Subscribe(this, static (_, self) => self.ApplyPercentage(isWidth: true),
                DebugHelper.LogError<ResizeImageViewModel>(nameof(ResizeImageViewModel), nameof(ApplyPercentage)))
            .AddTo(ref _disposables);

        PercentHeight.Skip(1).Subscribe(this, static (_, self) => self.ApplyPercentage(isWidth: false),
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

        SelectedConversionIndex.Skip(1).Subscribe(this, static (_, self) =>
        {
            self.UpdateOutputExtension();
            self.ReAdjustQualitySliderFromConversion();
        }, DebugHelper.LogError<ResizeImageViewModel>(
            nameof(ResizeImageViewModel), nameof(ReAdjustQualitySliderFromConversion)))
        .AddTo(ref _disposables);

        Quality.Skip(1).Subscribe(this, static (_, self) => self.ShowReset.Value = true,
                DebugHelper.LogError<ResizeImageViewModel>(nameof(ResizeImageViewModel), nameof(Quality)))
            .AddTo(ref _disposables);

        IsRemovingMetadata.Skip(1).Subscribe(this, static (_, self) => self.ShowReset.Value = true,
                DebugHelper.LogError<ResizeImageViewModel>(nameof(ResizeImageViewModel), nameof(IsRemovingMetadata)))
            .AddTo(ref _disposables);

        Compression.Skip(1).Subscribe(this, static (_, self) => self.ShowReset.Value = true,
                DebugHelper.LogError<ResizeImageViewModel>(nameof(ResizeImageViewModel), nameof(Compression)))
            .AddTo(ref _disposables);

        // Everything a save writes by
        Observable.Merge(
                DesiredPixelWidth.Skip(1).AsUnitObservable(),
                DesiredPixelHeight.Skip(1).AsUnitObservable(),
                IsKeepingAspectRatio.Skip(1).AsUnitObservable(),
                IsNoResize.Skip(1).AsUnitObservable(),
                Quality.Skip(1).AsUnitObservable(),
                SelectedConversionIndex.Skip(1).AsUnitObservable(),
                IsRemovingMetadata.Skip(1).AsUnitObservable(),
                Compression.Skip(1).AsUnitObservable(),
                shownTab.DistinctUntilChanged()
                    .Select(static tab => tab.Orientation.Current.Skip(1).AsUnitObservable())
                    .Switch(),
                effectsChanged,
                _estimateRequested)
            .Do(this, static (_, self) => self.BlankEstimate())
            .Debounce(EstimateDelay)
            // One at a time, as a compression cannot be stopped; of those asked for meanwhile, only the last is run
            .SubscribeAwait(this, static async (_, self, _) => await self.EstimateAsync().ConfigureAwait(false),
                DebugHelper.LogError<ResizeImageViewModel>(nameof(ResizeImageViewModel), nameof(EstimateAsync)),
                AwaitOperation.ThrottleFirstLast)
            .AddTo(ref _disposables);

        // Last, as it sets the values followed above
        shownTab.Subscribe(this, static (tab, self) => self.Follow(tab),
                DebugHelper.LogError<ResizeImageViewModel>(nameof(ResizeImageViewModel), nameof(Follow)))
            .AddTo(ref _disposables);
    }

    private bool HasImage => OriginalPixelWidth.Value > 0 && OriginalPixelHeight.Value > 0;

    // Stops the Size Estimate being worked out, if one is. Its source is not disposed, as that work may still read the token
    private void CancelEstimate()
    {
        lock (_estimateLock)
        {
            _estimateCts.Cancel();
            _estimateCts = new CancellationTokenSource();
        }
    }

    // What the Size Estimate was for has changed, so it is blank until the new one is worked out
    private void BlankEstimate()
    {
        lock (_estimateLock)
        {
            CancelEstimate();
            OutputFileSize.Value = string.Empty;
        }
    }

    // Works out the Size Estimate of a save with the settings as they are, and shows it unless they changed meanwhile
    private async Task EstimateAsync()
    {
        CancellationToken cancellationToken;
        lock (_estimateLock)
        {
            cancellationToken = _estimateCts.Token;
        }

        if (_tab is not { } tab || CreateWrite(tab) is not { } write)
        {
            return;
        }

        var size = await _writer.EstimateSizeAsync(tab, write, cancellationToken).ConfigureAwait(false);
        lock (_estimateLock)
        {
            if (!cancellationToken.IsCancellationRequested)
            {
                OutputFileSize.Value = size?.GetReadableFileSize() ?? string.Empty;
            }
        }
    }

    // Shows what the tab shows. Another image, or none, starts the size and quality over; the same one, as after its file
    // was renamed, keeps them
    private void Follow(TabViewModel tab)
    {
        var model = tab.Model;
        var isSameImage = ReferenceEquals(model, _model) && model.PixelWidth == OriginalPixelWidth.Value &&
                          model.PixelHeight == OriginalPixelHeight.Value;
        _tab = tab;
        _model = model;

        OriginalExtension.Value = ToFileType(model.FileInfo?.Extension);
        OriginalFileSize.Value = model.FileInfo is { Exists: true } file
            ? file.Length.GetReadableFileSize()
            : string.Empty;
        if (!isSameImage)
        {
            StartOver(model);
        }

        UpdateOutputExtension();
        _estimateRequested.OnNext(Unit.Default);
    }

    // Asks for the image's own size and quality, and empties both sizes when there is no image. The file type and the
    // options picked are kept, so Reset still shows for them
    private void StartOver(ImageModel model)
    {
        OriginalPixelWidth.Value = model.PixelWidth;
        OriginalPixelHeight.Value = model.PixelHeight;
        _aspectRatio = HasImage ? (double)model.PixelWidth / model.PixelHeight : 1;
        KeepOriginalSize();
        if (model.FileInfo is { } file)
        {
            UpdateQualitySliderState(file);
        }

        ShowReset.Value = SelectedConversionIndex.Value is not 0 || IsRemovingMetadata.Value ||
                          Compression.Value is not CompressionMode.None || !IsKeepingAspectRatio.Value;
    }

    // Sets the pixels from a percentage typed in; linked, the other side takes the same percentage
    private void ApplyPercentage(bool isWidth)
    {
        if (_isInternalChange || !HasImage ||
            !TryParsePercentage(isWidth ? PercentWidth.Value : PercentHeight.Value, out var percentage))
        {
            return;
        }

        _isInternalChange = true;
        try
        {
            if (isWidth || IsKeepingAspectRatio.Value)
            {
                DesiredPixelWidth.Value = PixelsAt(OriginalPixelWidth.Value, percentage).ToString(CultureInfo.InvariantCulture);
            }

            if (!isWidth || IsKeepingAspectRatio.Value)
            {
                DesiredPixelHeight.Value = PixelsAt(OriginalPixelHeight.Value, percentage).ToString(CultureInfo.InvariantCulture);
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

    // Asks for the image's own pixels, as a save that does not resize writes them; nothing when there is no image
    private void KeepOriginalSize()
    {
        var wasInternal = _isInternalChange;
        _isInternalChange = true;
        try
        {
            DesiredPixelWidth.Value = HasImage
                ? OriginalPixelWidth.Value.ToString(CultureInfo.InvariantCulture)
                : string.Empty;
            DesiredPixelHeight.Value = HasImage
                ? OriginalPixelHeight.Value.ToString(CultureInfo.InvariantCulture)
                : string.Empty;
        }
        finally
        {
            _isInternalChange = wasInternal;
        }

        SyncPercentagesFromPixels();
    }

    // Sets the percentages from the pixels asked for, as a share of the image's; nothing when there is no image
    private void SyncPercentagesFromPixels()
    {
        var wasInternal = _isInternalChange;
        _isInternalChange = true;
        try
        {
            if (!HasImage)
            {
                PercentWidth.Value = string.Empty;
                PercentHeight.Value = string.Empty;
                return;
            }

            if (TryGetPercentageOf(DesiredPixelWidth.Value, OriginalPixelWidth.Value, out var width))
            {
                PercentWidth.Value = width;
            }

            if (TryGetPercentageOf(DesiredPixelHeight.Value, OriginalPixelHeight.Value, out var height))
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
        CanSave.Value = HasImage && !(isSvg && _model is { IsSvgWithoutSize: true });
    }

    // ".jpg" as "JPG"
    private static string ToFileType(string? extension) =>
        string.IsNullOrEmpty(extension) ? string.Empty : extension.TrimStart('.').ToUpperInvariant();

    private void ReAdjustQualitySliderFromConversion()
    {
        if (_model?.FileInfo is { } file)
        {
            UpdateQualitySliderState(file);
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

        if (!HasImage)
        {
            return;
        }

        var pixelWidth = OriginalPixelWidth.Value;
        var pixelHeight = OriginalPixelHeight.Value;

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
    /// an image that is not a file. Then closes the tool, or keeps it for the next image when it is docked. It also
    /// stays open when the save is refused, as when the name a conversion needs is taken, which is shown.
    /// </summary>
    public async Task SaveImage()
    {
        // The tab is kept for the whole save, even if another becomes active meanwhile
        if (_tab is not { } tab || CreateWrite(tab) is not { } write)
        {
            return;
        }

        if (write.Destination is WriteDestination.Copy)
        {
            // A Single Image has no file to write over
            await SaveAsAsync(tab, write).ConfigureAwait(true);
            return;
        }

        await SaveAsync(tab, write).ConfigureAwait(true);
    }

    /// <summary>
    /// Asks where to save the resized image, then saves a copy there; the Shown File itself when it is picked.
    /// </summary>
    public async Task SaveImageAs()
    {
        if (_tab is { } tab && CreateWrite(tab) is { } write)
        {
            await SaveAsAsync(tab, write).ConfigureAwait(true);
        }
    }

    private async Task SaveAsAsync(TabViewModel tab, ShownFileWrite write)
    {
        var extension = ExtensionToWrite(tab);
        var suggested = Path.ChangeExtension(tab.FileInfo.CurrentValue?.FullName ?? SingleImageName, extension);
        var picked = await _pickFile(suggested, extension).ConfigureAwait(true);
        if (string.IsNullOrWhiteSpace(picked))
        {
            return;
        }

        // A copy onto the Shown File is written over itself by the save module
        var copy = new WriteDestination.Copy(Path.ChangeExtension(picked, extension));
        await SaveAsync(tab, write with { Destination = copy }).ConfigureAwait(true);
    }

    // Writes the image, then closes the tool unless it is docked. A save that was refused or failed left the file as it
    // was, so the user is told and the tool stays open to try again. The tool can be closed meanwhile, which stops no
    // save: only a failure is told then, as closing again would close one opened since
    private async Task SaveAsync(TabViewModel tab, ShownFileWrite write)
    {
        WriteResult result;
        ShowLoading(true);
        // The save goes first, and most leave another image to estimate
        CancelEstimate();
        try
        {
            result = await _writer.WriteAsync(tab, write).ConfigureAwait(true);
        }
        finally
        {
            ShowLoading(false);
        }

        if (MessageFor(result, write.Destination) is { } message)
        {
            _showMessage(message);
        }
        else if (_isDisposed)
        {
            return;
        }
        else if (State.Value is not (ToolWindowState.DockedLeft or ToolWindowState.DockedRight))
        {
            _close();
            return;
        }
        else if (IsCopyOfShownImage(tab, write, result))
        {
            // Nothing else shows it: the tab keeps the image it had, and the tool the size typed
            _showMessage(TranslationManager.Translation.FileSaved + Environment.NewLine +
                         LeftToRightText.Isolate(Path.GetFileName(result.WrittenPath) ?? string.Empty));
        }

        RequestMissingEstimate();
    }

    private void ShowLoading(bool isLoading)
    {
        if (!_isDisposed)
        {
            IsLoading.Value = isLoading;
        }
    }

    // Whether the save wrote another file than the one the tab shows. A copy picked onto that file was written over it
    private static bool IsCopyOfShownImage(TabViewModel tab, ShownFileWrite write, WriteResult result) =>
        result.Outcome is WriteOutcome.Written && write.Destination is WriteDestination.Copy &&
        !string.Equals(result.WrittenPath, tab.FileInfo.CurrentValue?.FullName, FilePaths.Comparison);

    // Asks again for a Size Estimate that a save stopped, when the save left the image and settings as they were
    private void RequestMissingEstimate()
    {
        if (!_isDisposed && string.IsNullOrEmpty(OutputFileSize.Value))
        {
            _estimateRequested.OnNext(Unit.Default);
        }
    }

    // What to tell the user about a save that wrote nothing; null when there is nothing to tell
    private static string? MessageFor(WriteResult result, WriteDestination destination) => result.Outcome switch
    {
        WriteOutcome.NameTaken when destination is WriteDestination.Replace replace =>
            TranslationManager.Translation.FileAlreadyExists + Environment.NewLine +
            LeftToRightText.Isolate(Path.GetFileName(replace.NewPath)),
        WriteOutcome.SvgHasNoSize => TranslationManager.Translation.SvgWithoutSizeNotSaved ?? string.Empty,
        WriteOutcome.Failed or WriteOutcome.SvgNotRasterized =>
            TranslationManager.Translation.UnexpectedError ?? string.Empty,
        _ => null
    };

    // The save the settings ask for, which both a save and its Size Estimate use: over the tab's file, or in its place in
    // another format. An image that is not a file is a copy, whose path the user picks. Null when there is nothing to save
    private ShownFileWrite? CreateWrite(TabViewModel tab)
    {
        if (!TryGetSize(out var width, out var height))
        {
            return null;
        }

        var file = tab.FileInfo.CurrentValue;
        var extension = ExtensionToWrite(tab);
        WriteDestination destination = file is null
            ? new WriteDestination.Copy(Path.ChangeExtension(SingleImageName, extension))
            : string.Equals(extension, file.Extension, StringComparison.OrdinalIgnoreCase)
                ? new WriteDestination.OverItself()
                : new WriteDestination.Replace(Path.ChangeExtension(file.FullName, extension));

        // The options are written in the same encode, so the file is written once and shown as it ends up
        var isSvg = SvgFileReader.HasSvgExtension(extension);
        var edits = new WriteEdits(Width: width, Height: height, Quality: QualityFor(extension),
            StripMetadata: !isSvg && IsRemovingMetadata.Value,
            Compression: isSvg ? CompressionMode.None : Compression.Value,
            IgnoreAspectRatio: !IsKeepingAspectRatio.Value);
        return new ShownFileWrite(WriteSource.SaveSource, edits, destination);
    }

    // The size asked for; a side that is not a number is 0, which keeps the aspect from the other. False when there is no
    // image, or neither side has a size, as a resize to nothing would only encode the image again. Not resizing, both
    // are 0, which the save module writes at the image's own size
    private bool TryGetSize(out uint w, out uint h)
    {
        if (IsNoResize.Value)
        {
            w = h = 0;
            return HasImage;
        }

        w = uint.TryParse(DesiredPixelWidth.CurrentValue, CultureInfo.InvariantCulture, out var width) ? width : 0;
        h = uint.TryParse(DesiredPixelHeight.CurrentValue, CultureInfo.InvariantCulture, out var height) ? height : 0;
        return HasImage && (w > 0 || h > 0);
    }

    private const string PngExtension = ".png";

    // The name suggested for an image that is not a file
    private const string SingleImageName = "PicView";

    // The format picked, else the image's own; PNG for an image that is not a file
    private string ExtensionToWrite(TabViewModel tab) =>
        GetExtensionFromSelectedItem() ?? tab.FileInfo.CurrentValue?.Extension ?? PngExtension;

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

    // Only a JPEG is written with the quality asked for
    private uint? QualityFor(string extension) =>
        !IsNoResize.Value && IsQualityEnabled.Value &&
        (extension.Equals(".jpg", StringComparison.OrdinalIgnoreCase) ||
         extension.Equals(".jpeg", StringComparison.OrdinalIgnoreCase))
            ? (uint)Quality.Value
            : null;

    public void ResetSettings()
    {
        KeepOriginalSize();
        if (_model?.FileInfo is { } fileInfo)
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
        ShowReset.Value = false;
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
        _isDisposed = true;
        _disposables.Dispose();
        CancelEstimate();
        _estimateRequested.Dispose();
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

        GC.SuppressFinalize(this);
    }
}
