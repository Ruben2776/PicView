using ImageMagick;
using PicView.Core.Config;
using PicView.Core.Icc;
using PicView.Core.IPlatform;
using PicView.Core.ViewModels;
using PicView.Tests.Navigation;

namespace PicView.Tests.Icc;

[Collection("Sequential")]
public class ColorManagementServiceTests : IDisposable
{
    private static readonly TimeSpan WaitLimit = TimeSpan.FromSeconds(10);
    private static readonly byte[] SrgbBytes = ColorProfiles.SRGB.ToByteArray();

    private readonly string _directory =
        Path.Combine(Path.GetTempPath(), "PicViewColorTests_" + Guid.NewGuid().ToString("N"));

    private readonly GlobalSettingsViewModel _settings;
    private readonly DisplayPlatform _platform = new();
    private int _reloads;

    public ColorManagementServiceTests()
    {
        SetDefaults();
        Directory.CreateDirectory(_directory);
        // Its write-throughs are not started, so nothing here reaches the stored settings
        _settings = new GlobalSettingsViewModel(static () => ValueTask.FromResult(true));
    }

    public void Dispose()
    {
        ColorTransforms.Current = ColorTransform.None;
        try
        {
            Directory.Delete(_directory, true);
        }
        catch (IOException)
        {
        }
    }

    [Fact]
    public void Defaults_CurrentIsNone()
    {
        using var service = Create();

        Assert.Same(ColorTransform.None, service.Current.CurrentValue);
        Assert.True(service.Current.CurrentValue.IsNone);
        Assert.Same(ColorTransform.None, ColorTransforms.Current);
        Assert.Null(service.TargetNote.CurrentValue);
        Assert.Null(service.ProofNote.CurrentValue);
        Assert.False(service.HasProofProfile.CurrentValue);
    }

    [Fact]
    public void CustomAdobeRgb_TargetIsThatProfile_AndReloads()
    {
        var adobe = ColorProfiles.AdobeRGB1998.ToByteArray();
        using var service = Create();

        _settings.CustomProfilePath.Value = Write("adobe.icc", adobe);
        _settings.ColorTargetIndex.Value = (int)ColorTarget.Custom;

        var current = service.Current.CurrentValue;
        Assert.NotNull(current.Target);
        Assert.Equal(adobe, current.Target.Bytes);
        Assert.Null(current.Proof);
        Assert.Same(current, ColorTransforms.Current);
        Assert.Null(service.TargetNote.CurrentValue);
        Assert.Equal(1, _reloads);
    }

    [Fact]
    public void CustomSrgbFile_CollapsesToNone_AndDoesNotReload()
    {
        using var service = Create();

        _settings.CustomProfilePath.Value = Write("srgb.icc", SrgbBytes);
        _settings.ColorTargetIndex.Value = (int)ColorTarget.Custom;

        Assert.Same(ColorTransform.None, service.Current.CurrentValue);
        Assert.Null(service.TargetNote.CurrentValue);
        Assert.Equal(0, _reloads);
    }

    [Fact]
    public void Recompute_MissingCustomFile_FallsBackToSrgbWithReason()
    {
        using var service = Create();

        _settings.CustomProfilePath.Value = Path.Combine(_directory, "gone.icc");
        _settings.ColorTargetIndex.Value = (int)ColorTarget.Custom;

        Assert.True(service.Current.CurrentValue.IsNone);
        Assert.Equal("Missing", service.TargetNote.CurrentValue);
        Assert.Equal(0, _reloads);
    }

    [Fact]
    public void Recompute_CustomFileMissingThenWritten_ReadsItAgain()
    {
        using var service = Create();
        var path = Path.Combine(_directory, "later.icc");
        _settings.CustomProfilePath.Value = path;
        _settings.ColorTargetIndex.Value = (int)ColorTarget.Custom;
        Assert.Equal("Missing", service.TargetNote.CurrentValue);

        Write("later.icc", ColorProfiles.AdobeRGB1998.ToByteArray());
        service.UpdateDisplay(0);

        Assert.NotNull(service.Current.CurrentValue.Target);
        Assert.Null(service.TargetNote.CurrentValue);
        Assert.Equal(1, _reloads);
    }

    [Fact]
    public void Recompute_ProofFileMissingThenWritten_ReadsItAgain()
    {
        using var service = Create();
        _settings.ProofProfilePath.Value = Path.Combine(_directory, "later.icc");
        Assert.Equal("Missing", service.ProofNote.CurrentValue);

        Write("later.icc", ColorProfiles.CoatedFOGRA39.ToByteArray());
        service.IsSoftProofing.Value = true;

        Assert.True(service.IsSoftProofing.Value);
        Assert.True(service.HasProofProfile.CurrentValue);
        Assert.Null(service.ProofNote.CurrentValue);
        Assert.NotNull(service.Current.CurrentValue.Proof);
    }

    [Fact]
    public void Recompute_ValidCustomFile_IsNotReadAgain()
    {
        using var service = Create();
        _settings.CustomProfilePath.Value = Write("adobe.icc", ColorProfiles.AdobeRGB1998.ToByteArray());
        _settings.ColorTargetIndex.Value = (int)ColorTarget.Custom;
        var target = service.Current.CurrentValue.Target;

        service.UpdateDisplay(0);

        Assert.Same(target, service.Current.CurrentValue.Target);
        Assert.Equal(1, _reloads);
    }

    [Fact]
    public void Custom_CmykFile_FallsBackToSrgbAsNotIcc()
    {
        using var service = Create();

        _settings.CustomProfilePath.Value = Write("fogra.icc", ColorProfiles.CoatedFOGRA39.ToByteArray());
        _settings.ColorTargetIndex.Value = (int)ColorTarget.Custom;

        Assert.True(service.Current.CurrentValue.IsNone);
        Assert.Equal("NotIcc", service.TargetNote.CurrentValue);
    }

    [Fact]
    public void Display_SystemColorManaged_IsNoneWithNote()
    {
        _platform.Profile = ColorProfiles.AdobeRGB1998.ToByteArray();
        _platform.IsManaged = true;
        using var service = Create();

        _settings.ColorTargetIndex.Value = (int)ColorTarget.Display;
        service.UpdateDisplay(1);

        Assert.True(service.Current.CurrentValue.IsNone);
        Assert.Equal("SystemColorManaged", service.TargetNote.CurrentValue);
        Assert.Equal(0, _reloads);
    }

    [Fact]
    public void SetWindow_ReadsNothing_AndTheDisplayTargetReadsThatWindowsDisplay()
    {
        _platform.Profile = ColorProfiles.AdobeRGB1998.ToByteArray();
        using var service = Create();
        var reads = _platform.Reads;

        // An activation while the target is sRGB only names the window
        service.SetWindow(7);
        Assert.Equal(reads, _platform.Reads);

        _settings.ColorTargetIndex.Value = (int)ColorTarget.Display;

        Assert.Equal(7, _platform.LastHandle);
        Assert.NotNull(service.Current.CurrentValue.Target);
        Assert.Equal(1, _reloads);
    }

    [Fact]
    public void Display_WithoutPlatform_IsNone()
    {
        using var service = new ColorManagementService(_settings, null, IsSrgb, CountReload);

        _settings.ColorTargetIndex.Value = (int)ColorTarget.Display;
        service.UpdateDisplay(1);

        Assert.True(service.Current.CurrentValue.IsNone);
        Assert.Null(service.TargetNote.CurrentValue);
    }

    [Fact]
    public void Display_UpdateDisplaySameBytes_DoesNotReload()
    {
        _platform.Profile = ColorProfiles.AdobeRGB1998.ToByteArray();
        using var service = Create();
        _settings.ColorTargetIndex.Value = (int)ColorTarget.Display;
        var before = service.Current.CurrentValue;
        Assert.NotNull(before.Target);
        Assert.Equal(1, _reloads);

        // Another monitor with the same profile: equal bytes in a new array
        _platform.Profile = ColorProfiles.AdobeRGB1998.ToByteArray();
        service.UpdateDisplay(2);

        Assert.Same(before, service.Current.CurrentValue);
        Assert.Equal(1, _reloads);
    }

    [Fact]
    public void Display_UpdateDisplayNewBytes_Reloads()
    {
        _platform.Profile = ColorProfiles.AdobeRGB1998.ToByteArray();
        using var service = Create();
        _settings.ColorTargetIndex.Value = (int)ColorTarget.Display;
        Assert.Equal(1, _reloads);

        var other = ColorProfiles.AppleRGB.ToByteArray();
        _platform.Profile = other;
        service.UpdateDisplay(2);

        Assert.Equal(other, service.Current.CurrentValue.Target?.Bytes);
        Assert.Equal(2, _reloads);
    }

    [Fact]
    public void SoftProofing_WithoutProofProfile_TurnsItselfOff()
    {
        using var service = Create();

        service.IsSoftProofing.Value = true;

        Assert.False(service.IsSoftProofing.Value);
        Assert.False(service.HasProofProfile.CurrentValue);
        Assert.True(service.Current.CurrentValue.IsNone);
        Assert.Equal(0, _reloads);
    }

    [Fact]
    public void SoftProofing_WithCmykProof_ProofIsSet()
    {
        using var service = Create();
        _settings.ProofProfilePath.Value = Write("fogra.icc", ColorProfiles.CoatedFOGRA39.ToByteArray());
        Assert.True(service.HasProofProfile.CurrentValue);
        Assert.Equal(0, _reloads);

        service.IsSoftProofing.Value = true;

        Assert.True(service.IsSoftProofing.Value);
        Assert.Equal(IccDataColorSpace.Cmyk, service.Current.CurrentValue.Proof?.ColorSpace);
        Assert.Null(service.Current.CurrentValue.Target);
        Assert.Null(service.ProofNote.CurrentValue);
        Assert.Equal(1, _reloads);
    }

    [Fact]
    public void ProofProfile_GrayFile_IsNotIcc()
    {
        var gray = ColorProfiles.AdobeRGB1998.ToByteArray();
        "GRAY"u8.CopyTo(gray.AsSpan(16));
        using var service = Create();

        _settings.ProofProfilePath.Value = Write("gray.icc", gray);

        Assert.False(service.HasProofProfile.CurrentValue);
        Assert.Equal("NotIcc", service.ProofNote.CurrentValue);
    }

    [Fact]
    public async Task SetSoftProofing_FlippedTwiceQuickly_ReloadsOnceAfterTheLast()
    {
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var calls = 0;
        using var service = new ColorManagementService(_settings, _platform, IsSrgb, async () =>
        {
            if (Interlocked.Increment(ref calls) == 1)
            {
                await release.Task.ConfigureAwait(false);
            }
        });
        _settings.ProofProfilePath.Value = Write("fogra.icc", ColorProfiles.CoatedFOGRA39.ToByteArray());

        // The first reload starts and is held; the two flips land while it runs, and none of them waits for it
        service.IsSoftProofing.Value = true;
        service.IsSoftProofing.Value = false;
        service.IsSoftProofing.Value = true;
        Assert.Equal(1, Volatile.Read(ref calls));

        release.SetResult();
        await service.Reloading.WaitAsync(WaitLimit, TestContext.Current.CancellationToken);

        Assert.Equal(2, Volatile.Read(ref calls));
        Assert.NotNull(service.Current.CurrentValue.Proof);
        Assert.Same(service.Current.CurrentValue, ColorTransforms.Current);
    }

    private ColorManagementService Create() => new(_settings, _platform, IsSrgb, CountReload);

    private ValueTask CountReload()
    {
        Interlocked.Increment(ref _reloads);
        return ValueTask.CompletedTask;
    }

    private static bool IsSrgb(IccProfile profile) => profile.Bytes.AsSpan().SequenceEqual(SrgbBytes);

    private string Write(string fileName, byte[] bytes)
    {
        var path = Path.Combine(_directory, fileName);
        File.WriteAllBytes(path, bytes);
        return path;
    }

    // A display whose profile and system color management a test sets
    private sealed class DisplayPlatform : TestTabServices.OrdinalPlatform, IPlatformSpecificService
    {
        public byte[]? Profile { get; set; }
        public bool IsManaged { get; set; }

        public int Reads { get; private set; }
        public nint LastHandle { get; private set; }

        public byte[]? GetDisplayColorProfile(nint windowHandle)
        {
            Reads++;
            LastHandle = windowHandle;
            return Profile;
        }

        public bool IsSystemColorManaged(nint windowHandle) => IsManaged;
    }
}
