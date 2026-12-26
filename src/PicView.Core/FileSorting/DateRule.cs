namespace PicView.Core.FileSorting;

/// <summary>
/// Which date the Date field takes for a file (ADR-0052): the file manager's when following it, else the EXIF date
/// taken, with the creation time where there is none.
/// </summary>
/// <param name="FollowsFileManager">Whether the file manager's date applies: Follow System Sorting is on and the
/// platform has a file manager to ask.</param>
public readonly record struct DateRule(bool FollowsFileManager)
{
    /// <summary>
    /// The rule in effect for the stored setting. Where the platform has no file manager, the EXIF rule applies
    /// whatever the setting says.
    /// </summary>
    public static DateRule For(DirectoryOrders? orders) =>
        new(Settings.Sorting.FollowSystemSorting && orders?.CanFollow == true);

    /// <summary>
    /// The date a file takes where no date was read for it.
    /// </summary>
    public DateFallback Fallback => FollowsFileManager ? DateFallback.EarlierOfCreatedAndWritten : DateFallback.CreationTime;
}
