namespace PicView.Core.Availability;

/// <summary>
/// The condition that decides whether an Action can run right now (ADR-0054). <see cref="ActionRules.RuleOf"/> names
/// the rule of each Action and <see cref="ActionRules.Answer"/> evaluates it.
/// </summary>
public enum ActionRule
{
    /// <summary>The Action has no rule and is always available.</summary>
    Always,

    /// <summary>The Tab has a file.</summary>
    HasFile,

    /// <summary>The Tab has an image the save module can write.</summary>
    HasImage,

    /// <summary>The image can be copied to the clipboard.</summary>
    CanCopyImage,

    /// <summary>The file order is not following the system sorting.</summary>
    CanSort,

    /// <summary>An image is shown, and zooming is neither replaced by scrolling nor covered by the gallery.</summary>
    CanZoom,

    /// <summary>The image can be reset, turned or flipped.</summary>
    CanTransform,

    /// <summary>The image can be cropped.</summary>
    CanCrop,

    /// <summary>The image can be printed or saved as a PDF.</summary>
    CanPrint,

    /// <summary>The file has an extension the optimizer handles.</summary>
    CanOptimize,

    /// <summary>A readable proof profile is set, so soft-proofing can be turned on.</summary>
    CanSoftProof,

    /// <summary>The Tab's view can be closed back to the start-up menu.</summary>
    ShowsCloseImage,

    /// <summary>The Tab can navigate forwards. Answered by the Tab, not by <see cref="ActionRules.Answer"/>.</summary>
    CanNavigateForwards,

    /// <summary>The Tab can navigate backwards. Answered by the Tab, not by <see cref="ActionRules.Answer"/>.</summary>
    CanNavigateBackwards
}
