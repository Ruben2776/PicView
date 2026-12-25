using ImageMagick;
using PicView.Core.ImageEffects;

namespace PicView.Tests.Effects;

public sealed class ImageEffectsHelperTests
{
    private const int Size = 101;

    [Fact]
    public void Vignette_AtFullStrength_LeavesCenterWhiteAndDarkensCorners()
    {
        using var image = WhiteImage();

        ImageEffectsHelper.ApplyImageEffects(image, new ImageEffectConfig { Vignette = 100 }, CancellationToken.None);

        Assert.Equal(255, GrayAt(image, Size / 2, Size / 2));
        Assert.Equal(0, GrayAt(image, 0, 0));
    }

    [Fact]
    public void Vignette_AtHalfStrength_DarkensCornersLessThanFullStrength()
    {
        using var image = WhiteImage();

        ImageEffectsHelper.ApplyImageEffects(image, new ImageEffectConfig { Vignette = 50 }, CancellationToken.None);

        Assert.Equal(255, GrayAt(image, Size / 2, Size / 2));
        Assert.InRange(GrayAt(image, 0, 0), 120, 135);
    }

    [Fact]
    public void Vignette_AtZeroStrength_LeavesImageUnchanged()
    {
        using var image = WhiteImage();

        ImageEffectsHelper.ApplyImageEffects(image, new ImageEffectConfig { Vignette = 0 }, CancellationToken.None);

        Assert.Equal(255, GrayAt(image, Size / 2, Size / 2));
        Assert.Equal(255, GrayAt(image, 0, 0));
    }

    private static MagickImage WhiteImage() => new(MagickColors.White, Size, Size);

    private static int GrayAt(MagickImage image, int x, int y)
    {
        using var pixels = image.GetPixels();
        var values = pixels.GetPixel(x, y).ToArray();
        return values[0] * 255 / Quantum.Max;
    }
}