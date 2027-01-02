using Avalonia.Controls;
using PicView.Avalonia.Resizing;

namespace PicView.Tests.ImageInfo;

/// <summary>
/// How the Image Info window keeps the pixel width and height in the image's aspect ratio while they are typed in.
/// </summary>
[Collection("Sequential")]
public class AspectRatioHelperTests
{
    // A 640 x 480 image, 4:3
    private const double AspectRatio = 640d / 480d;

    [AvaloniaFact]
    public void EditingWidth_ComputesHeightFromTheImageRatio()
    {
        var (width, height) = Boxes("320", "240");

        AspectRatioHelper.SetAspectRatioForTextBox(width, height, true, AspectRatio, 640, 480);

        Assert.Equal("320", width.Text);
        Assert.Equal("240", height.Text);
    }

    [AvaloniaFact]
    public void EditingHeight_ComputesWidthFromTheImageRatio()
    {
        var (width, height) = Boxes("640", "120");

        AspectRatioHelper.SetAspectRatioForTextBox(width, height, false, AspectRatio, 640, 480);

        Assert.Equal("160", width.Text);
        Assert.Equal("120", height.Text);
    }

    [AvaloniaFact]
    public void ClearingWidth_LeavesTheHeightBoxAlone()
    {
        // Deleting the last digit of the width used to cut the last character of the height box
        var (width, height) = Boxes("", "12");

        AspectRatioHelper.SetAspectRatioForTextBox(width, height, true, AspectRatio, 640, 480);

        Assert.Equal("", width.Text);
        Assert.Equal("12", height.Text);
    }

    [AvaloniaFact]
    public void TypingWidth_WhileTheHeightBoxIsNotANumber_StillComputesHeight()
    {
        // An empty or invalid height box used to make the valid width box lose its last digit instead
        var (width, height) = Boxes("320", "");

        AspectRatioHelper.SetAspectRatioForTextBox(width, height, true, AspectRatio, 640, 480);

        Assert.Equal("320", width.Text);
        Assert.Equal("240", height.Text);
    }

    [AvaloniaFact]
    public void TypingHeight_WhileTheWidthBoxIsNotANumber_StillComputesWidth()
    {
        var (width, height) = Boxes("", "120");

        AspectRatioHelper.SetAspectRatioForTextBox(width, height, false, AspectRatio, 640, 480);

        Assert.Equal("160", width.Text);
        Assert.Equal("120", height.Text);
    }

    [AvaloniaFact]
    public void NonDigitTypedInWidth_IsRemovedAndHeightFollows()
    {
        var (width, height) = Boxes("32a", "240");

        AspectRatioHelper.SetAspectRatioForTextBox(width, height, true, AspectRatio, 640, 480);

        Assert.Equal("32", width.Text);
        Assert.Equal("24", height.Text);
    }

    [AvaloniaFact]
    public void NonDigitTypedInHeight_IsRemovedAndWidthFollows()
    {
        var (width, height) = Boxes("640", "12a");

        AspectRatioHelper.SetAspectRatioForTextBox(width, height, false, AspectRatio, 640, 480);

        Assert.Equal("16", width.Text);
        Assert.Equal("12", height.Text);
    }

    [AvaloniaFact]
    public void Percentage_SetsBothBoxesToThatPartOfTheImage()
    {
        var (width, height) = Boxes("50%", "480");

        AspectRatioHelper.SetAspectRatioForTextBox(width, height, true, AspectRatio, 640, 480);

        Assert.Equal(320u, uint.Parse(width.Text!));
        Assert.Equal("240", height.Text);
    }

    private static (TextBox Width, TextBox Height) Boxes(string width, string height) =>
        (new TextBox { Text = width }, new TextBox { Text = height });
}