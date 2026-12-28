namespace PicView.Core.Gallery;

/// <summary>
/// What the left mouse button does in the gallery. Finger and pen are not affected. The settings file stores the
/// numbers, so a value keeps its number and a removed number is never reused.
/// </summary>
public enum GalleryMouseBehavior
{
    /// <summary>A click opens the image, and a drag takes the image out of the gallery.</summary>
    DragImage = 0,

    /// <summary>A click opens the image, and a drag does nothing.</summary>
    NoDragging = 1,

    /// <summary>A drag scrolls the gallery.</summary>
    DragToScroll = 2
}

public static class GalleryMouseBehaviors
{
    /// <summary>The stored behavior itself when it is one of the three, else DragImage.</summary>
    public static GalleryMouseBehavior Validate(GalleryMouseBehavior stored)
    {
        return IsChoice((int)stored) ? stored : GalleryMouseBehavior.DragImage;
    }

    /// <summary>Whether the index is the number of one of the three behaviors.</summary>
    public static bool IsChoice(int index)
    {
        return (GalleryMouseBehavior)index is GalleryMouseBehavior.DragImage or GalleryMouseBehavior.NoDragging
            or GalleryMouseBehavior.DragToScroll;
    }

    /// <summary>Whether the behavior hides the gallery's scrollbar, which only DragToScroll does.</summary>
    public static bool HidesScrollBar(GalleryMouseBehavior behavior)
    {
        return behavior == GalleryMouseBehavior.DragToScroll;
    }
}
