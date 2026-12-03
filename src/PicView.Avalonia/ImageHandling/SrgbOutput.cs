using Avalonia.Media.Imaging;
using PicView.Core.DebugTools;
using PicView.Core.Icc;
using PicView.Core.Models;
using PicView.Core.ViewModels;

namespace PicView.Avalonia.ImageHandling;

/// <summary>
/// The pixels that leave PicView as sRGB: Print, Copy image and Crop. While a color management option is on, the
/// bitmap a tab shows is converted to the display or custom profile, or soft proofed, and that must not reach output.
/// </summary>
internal static class SrgbOutput
{
    /// <summary>
    /// The sRGB pixels of what <paramref name="tab"/> shows. That is <paramref name="shown"/> itself when the shown
    /// model was decoded with no color transform (<see cref="ImageModel.ColorTransform" />, whatever the transform is
    /// now), when it is a Stand-in (not the model's image) or when the model has no file, such as a Base64 or temp-file
    /// Single Image, or when the file cannot be decoded again. Otherwise it is the file decoded with
    /// <see cref="ColorTransform.None" />.
    /// </summary>
    /// <param name="owned">Whether the caller must dispose the result. It is never true for <paramref name="shown"/>.</param>
    public static Bitmap For(TabViewModel tab, Bitmap shown, out bool owned)
    {
        owned = false;
        if (tab.Model.ColorTransform.IsNone || !ReferenceEquals(shown, tab.Model.Image)
            || tab.Model.FileInfo is not { } file)
        {
            return shown;
        }

        var tiffPage = tab.Model.TiffNavigation is { CurrentPage: > 0 } navigation ? navigation.CurrentPage : 0;
        var model = GetImageModel.GetImageModelSync(file, transform: ColorTransform.None);
        if (model is null)
        {
            return shown;
        }

        try
        {
            object? chosen = model.Image;
            if (tiffPage > 0 && model.TiffNavigation?.Pages is { } pages && tiffPage < pages.Length)
            {
                chosen = pages[tiffPage];
            }

            if (chosen is not Bitmap bitmap)
            {
                return shown;
            }

            // Everything the model holds but is not returned is disposed
            if (!ReferenceEquals(model.Image, chosen))
            {
                (model.Image as IDisposable)?.Dispose();
            }

            if (model.TiffNavigation?.Pages is { } all)
            {
                foreach (var page in all)
                {
                    if (!ReferenceEquals(page, chosen) && !ReferenceEquals(page, model.Image))
                    {
                        (page as IDisposable)?.Dispose();
                    }
                }
            }

            model.Image = null;
            model.TiffNavigation = null;
            owned = true;
            return bitmap;
        }
        catch (Exception e)
        {
            DebugHelper.LogDebug(nameof(SrgbOutput), nameof(For), e);
            return shown;
        }
        finally
        {
            model.Dispose();
        }
    }
}
