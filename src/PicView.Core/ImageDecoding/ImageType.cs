namespace PicView.Core.ImageDecoding;

public enum ImageType
{
    Invalid,
    AnimatedGif,
    AnimatedWebp,
    AnimatedAvif,
    AnimatedPng,
    Bitmap,
    Svg,
    MotionPhoto,
}

public static class ImageTypeExtensions
{
    /// <summary>Whether an image of this type plays: an animated GIF, WebP, AVIF or PNG.</summary>
    public static bool IsAnimated(this ImageType type) =>
        type is ImageType.AnimatedGif or ImageType.AnimatedWebp or ImageType.AnimatedAvif or ImageType.AnimatedPng;
}
