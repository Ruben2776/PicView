using Cysharp.Text;
using PicView.Core.Extensions;
using PicView.Core.Localization;

namespace PicView.Core.Titles;

/// <summary>
/// Provides methods for generating window titles for image display,
/// including the ability to format titles with image properties such as
/// file name, resolution, zoom level, and aspect ratio.
/// </summary>
public static class ImageTitleFormatter
{
    private const int NormalZoomLevel = 100;
    private const int NoZoomLevel = 0;
    private const string AppNameSuffix = " - " + StringExtensions.AppName;
    
    /// <summary>
    /// Generates window title strings based on provided image and display-related metadata.
    /// The resulting titles include information such as the file name, image dimensions, file size,
    /// aspect ratio, zoom percentage, and application name.
    /// </summary>
    public static WindowTitles GenerateTitleStrings(ImageTitleInfo info, int zoom)
        => GenerateTitleStrings(info.FileInfo.Name, info, zoom);

    /// <summary>
    /// Generates window title strings based on provided image and display-related metadata.
    /// The resulting titles include information such as the file name, image dimensions, file size,
    /// aspect ratio, zoom percentage, and application name.
    /// </summary>
    public static WindowTitles GenerateTitleStrings(string displayName, ImageTitleInfo info, int zoom)
    {
        // Everything after the name is the same in all three titles. It is built once, with the aspect ratio and
        // the file size written straight into the builder, and each title is then one allocation
        using var sb = ZString.CreateStringBuilder(true);

        sb.Append(' ');
        sb.Append(info.Index + 1);
        sb.Append('/');
        sb.Append(info.FileCount);
        sb.Append(' ');
        sb.Append(info.FileCount == 1 ? TranslationManager.Translation?.File : TranslationManager.Translation?.Files);
        sb.Append(" (");
        sb.Append(info.Width);
        sb.Append(" x ");
        sb.Append(info.Height);
        sb.Advance(WriteAspectRatio(sb.GetSpan(AspectRatioFormatter.MaxAspectRatioLength), info.Width, info.Height));
        sb.Append(") "); 
        if (info.FileInfo is not null && info.FileInfo.Exists)
        {
            sb.Advance(WriteFileSize(sb.GetSpan(FileExtensions.MaxReadableFileSizeLength), info.FileInfo.Length));
        }

        sb.Advance(WriteZoomPercentage(sb.GetSpan(MaxZoomLength), zoom));
        sb.Append(SoftProofSuffix(info.ProofDescription));

        var details = sb.AsSpan();
        var name = info.FileInfo.Name;
        var baseTitle = string.Concat(displayName, details);
        var fullTitle = string.Concat(displayName, details, AppNameSuffix);

        // The full-path title is the base title with the name replaced by the path. When the title starts with the
        // name and the details do not hold it too, that is the path followed by the details, with nothing to search
        var filePathTitle = string.Equals(displayName, name, StringComparison.Ordinal) &&
                            !details.Contains(name, StringComparison.Ordinal)
            ? string.Concat(info.FileInfo.FullName, details)
            : baseTitle.Replace(name, info.FileInfo.FullName);

        return new WindowTitles
        {
            BaseTitle = baseTitle,
            TitleWithAppName = fullTitle,
            FilePathTitle = filePathTitle
        };
    }
    
    /// <summary>
    /// Generates window title strings for two images displayed side-by-side.
    /// The resulting format is similar to: image.png (753 x 1090) 209.99 KB ⇜ || ⇝ image2.jpg (1024 x 1440) 201.8 KB [99 & 100 / 100 Files]
    /// </summary>
    /// <param name="first">Information about the first image.</param>
    /// <param name="second">Information about the second image.</param>
    /// <param name="filesList">A read-only list of all files in the current file collection.</param>
    /// <returns>A <see cref="WindowTitles"/> struct containing the generated side-by-side titles.</returns>
    public static WindowTitles GenerateTitleForSideBySide(ImageTitleInfo first, ImageTitleInfo second,int zoom, IReadOnlyList<FileInfo> filesList)
    {
        using var sb = ZString.CreateStringBuilder(true);

        // First image details
        var firstName = first.FileInfo.Name;
        var secondName = second.FileInfo.Name;
        sb.Append(firstName);
        sb.Append(" (");
        sb.Append(first.Width);
        sb.Append(" x ");
        sb.Append(first.Height);
        sb.Advance(WriteAspectRatio(sb.GetSpan(AspectRatioFormatter.MaxAspectRatioLength), first.Width, first.Height));
        sb.Append(") ");
        sb.Advance(WriteFileSize(sb.GetSpan(FileExtensions.MaxReadableFileSizeLength), first.FileInfo.Length));

        // Separator
        sb.Append(" \u21dc || \u21dd ");

        // Second image details
        var secondNameStart = sb.Length;
        sb.Append(secondName);
        sb.Append(" (");
        sb.Append(second.Width);
        sb.Append(" x ");
        sb.Append(second.Height);
        sb.Advance(WriteAspectRatio(sb.GetSpan(AspectRatioFormatter.MaxAspectRatioLength), second.Width, second.Height));
        sb.Append(") ");
        if (second.FileInfo is not null)
        {
            sb.Advance(WriteFileSize(sb.GetSpan(FileExtensions.MaxReadableFileSizeLength), second.FileInfo.Length));
        }

        // File count group
        sb.Append(" [");
        sb.Append(first.Index);
        sb.Append(" & ");
        sb.Append(second.Index);
        sb.Append(" / ");
        sb.Append(filesList.Count);
        sb.Append(' ');
        sb.Append(filesList.Count == 1 ? TranslationManager.Translation?.File : TranslationManager.Translation?.Files);
        sb.Append(']');
        
        sb.Advance(WriteZoomPercentage(sb.GetSpan(MaxZoomLength), zoom));
        // Both images show through the same proof, so the combined title names it once
        sb.Append(SoftProofSuffix(first.ProofDescription));

        var title = sb.AsSpan();
        var baseTitle = title.ToString();
        var fullTitle = string.Concat(title, AppNameSuffix);

        // The full-path title is the base title with each name swapped for its path. The names sit where they were
        // appended, so the title is put together around them in one go, with nothing to search for
        var filePathTitle = string.Concat(
            first.FileInfo.FullName,
            title[firstName.Length..secondNameStart],
            second.FileInfo.FullName,
            title[(secondNameStart + secondName.Length)..]);

        return new WindowTitles
        {
            BaseTitle = baseTitle,
            TitleWithAppName = fullTitle,
            FilePathTitle = filePathTitle
        };
    }

    public static WindowTitles GenerateTiffTitleStrings(ImageTitleInfo info, int zoom, int? currentPage, int? pageCount)
    {
        var namePart = $"{info.FileInfo.Name} [{currentPage + 1}/{pageCount}]";
        return GenerateTitleStrings(namePart, info, zoom);
    }


    /// <summary>
    /// Generates a window title for a single image, including its name, resolution, aspect ratio, and zoom level.
    /// </summary>
    /// <param name="width">The width of the image in pixels.</param>
    /// <param name="height">The height of the image in pixels.</param>
    /// <param name="name">Display name of the image.</param>
    /// <param name="zoomValue">The current zoom level of the image as a string value.</param>
    /// <returns>A <see cref="WindowTitles"/> struct containing the generated titles for the single image.</returns>
    public static WindowTitles GenerateTitleForSingleImage(uint width, uint height, string name, int zoomValue, string? proofDescription = null)
    {
        using var sb = ZString.CreateStringBuilder(true);

        // Build the base title (common parts)
        sb.Append(name);
        sb.Append(" (");
        sb.Append(width);
        sb.Append(" x ");
        sb.Append(height);
        sb.Advance(WriteAspectRatio(sb.GetSpan(AspectRatioFormatter.MaxAspectRatioLength), width, height));
        sb.Append(") "); 

        // Add zoom information if applicable
        sb.Advance(WriteZoomPercentage(sb.GetSpan(MaxZoomLength), zoomValue));
        if (SoftProofSuffix(proofDescription) is { } suffix)
        {
            // The title ends in a space when there is no zoom, which is the gap the suffix needs
            sb.Append(sb.AsSpan()[^1] is ' ' ? suffix.AsSpan(1) : suffix);
        }

        var baseTitle = sb.ToString(); // Save the base title (without AppName)

        // Full title with AppName
        var fullTitle = $"{baseTitle} - {StringExtensions.AppName}";

        return new WindowTitles
        {
            BaseTitle = baseTitle,
            TitleWithAppName = fullTitle,
            FilePathTitle = baseTitle
        };
    }
    
    /// <summary>
    /// " — Soft proof (<paramref name="proofDescription"/>)", or null when that is null, which is no proof. The
    /// description is read from a profile file, so its control characters are dropped.
    /// </summary>
    private static string? SoftProofSuffix(string? proofDescription)
    {
        if (proofDescription is null)
        {
            return null;
        }

        var name = TranslationManager.Translation?.SoftProof ?? "Soft proof";
        var description = string.Concat(proofDescription.Where(static c => !char.IsControl(c)));
        return description.Length is 0 ? $" — {name}" : $" — {name} ({description})";
    }

    // ", " and "%" around a double, which is at most 24 characters
    private const int MaxZoomLength = 32;

    /// <summary>
    /// Writes ", {zoom}%", or nothing when the zoom is 0 or 100%, and returns the number of characters written.
    /// </summary>
    private static int WriteZoomPercentage(Span<char> destination, int zoomValue)
    {
        if (zoomValue is NoZoomLevel or NormalZoomLevel)
        {
            return 0;
        }

        destination[0] = ',';
        destination[1] = ' ';
        // Formatted as StringExtensions.CombineWithPercentage does
        if (!((double)zoomValue).TryFormat(destination[2..], out var written))
        {
            return 2;
        }

        destination[2 + written] = '%';
        return written + 3;
    }

    /// <summary>
    /// Writes what <see cref="AspectRatioFormatter.FormatAspectRatio"/> returns, without the string in between,
    /// and returns the number of characters written.
    /// </summary>
    private static int WriteAspectRatio(Span<char> destination, uint width, uint height)
    {
        AspectRatioFormatter.TryFormatAspectRatio(width, height, destination, out var written);
        return written;
    }

    /// <summary>
    /// Writes what <see cref="FileExtensions.GetReadableFileSize"/> returns, without the string in between,
    /// and returns the number of characters written.
    /// </summary>
    private static int WriteFileSize(Span<char> destination, long fileSize)
    {
        fileSize.TryFormatReadableFileSize(destination, out var written);
        return written;
    }
}
