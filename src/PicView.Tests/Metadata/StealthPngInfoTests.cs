using ImageMagick;
using PicView.Core.Metadata;

namespace PicView.Tests.Metadata;

public class StealthPngInfoTests
{
    [Theory]
    [InlineData("stealth_pnginfo", false, true)]
    [InlineData("stealth_pngcomp", true, true)]
    [InlineData("stealth_rgbinfo", false, false)]
    [InlineData("stealth_rgbcomp", true, false)]
    public void ReadStealth_EverySignatureVariant_RecoversParameters(
        string signature,
        bool compressed,
        bool useAlpha)
    {
        var path = SdTestFiles.WriteStealthPng(signature, compressed, useAlpha);
        try
        {
            var metadata = SdMetadataReader.ReadStealth(new FileInfo(path));

            Assert.NotNull(metadata);
            Assert.Equal(SdSource.Pixels, metadata.Source);
            Assert.Equal("a hidden prompt, masterpiece", metadata.Prompt);
            Assert.Equal("visible metadata", metadata.NegativePrompt);
            Assert.Contains("Steps: 28", metadata.Settings);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void ReadStealth_SetsPixelsSourceAndDetail()
    {
        var path = SdTestFiles.WriteStealthPng("stealth_pngcomp", compressed: true, useAlpha: true);
        try
        {
            var metadata = SdMetadataReader.ReadStealth(new FileInfo(path));

            Assert.NotNull(metadata);
            Assert.Equal(SdSource.Pixels, metadata.Source);
            Assert.Equal(SdContainer.Png, metadata.Container);
            Assert.False(metadata.IsEditable);
            Assert.Equal("alpha, compressed", metadata.StealthDetail);
        }
        finally
        {
            File.Delete(path);
        }
    }

    // About 17 KB of gzip in the pixels that inflates to 17 MB is refused rather than allocated
    [Fact]
    public void ReadStealth_PayloadInflatingPastTheCap_ReturnsNull()
    {
        var text = new byte[17 * 1024 * 1024];
        Array.Fill(text, (byte)'a');
        var path = SdTestFiles.WriteStealthPng("stealth_rgbcomp", compressed: true, useAlpha: false, text);
        try
        {
            Assert.Null(SdMetadataReader.ReadStealth(new FileInfo(path)));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void ReadStealth_OrdinaryImage_ReturnsNull()
    {
        var path = Path.Combine(Path.GetTempPath(), $"picview_plain_{Guid.NewGuid():N}.png");
        using (var image = new MagickImage(MagickColors.CornflowerBlue, 64, 64))
        {
            image.Write(path);
        }

        try
        {
            Assert.Null(SdMetadataReader.ReadStealth(new FileInfo(path)));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void ReadStealth_MissingFile_ReturnsNull()
    {
        var missing = new FileInfo(Path.Combine(Path.GetTempPath(), $"picview_absent_{Guid.NewGuid():N}.png"));

        Assert.Null(SdMetadataReader.ReadStealth(missing));
    }

    [Fact]
    public void ReadStealth_CancelledBeforeStart_Throws()
    {
        var path = SdTestFiles.WriteStealthPng("stealth_pnginfo", compressed: false, useAlpha: true);
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        try
        {
            Assert.Throws<OperationCanceledException>(
                () => SdMetadataReader.ReadStealth(new FileInfo(path), cts.Token));
        }
        finally
        {
            File.Delete(path);
        }
    }
}
