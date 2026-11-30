using PicView.Avalonia.Printing;
using PicView.Core.ImageDecoding;
using PicView.Core.Models;
using PicView.Tests.Svg;

namespace PicView.Tests.Print;

[Collection("Sequential")]
public class PrintSourceSvgTests : IDisposable
{
    private readonly string _path = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName() + ".svg");

    public PrintSourceSvgTests()
    {
        SetDefaults();
        File.WriteAllText(_path, SvgFallbackTests.FilterAndTextSvg);
    }

    public void Dispose() => File.Delete(_path);

    [AvaloniaFact]
    public void From_SvgDrawing_TakesTheSvgsAspectRatio()
    {
        var tab = SvgFallbackTests.CreateTab(new ImageModel
        {
            Image = SvgFallbackTests.Drawing(), FileInfo = new FileInfo(_path), ImageType = ImageType.Svg
        });

        using var source = PrintSource.From(tab);

        Assert.NotNull(source);
        Assert.Equal(2, source.Width / (double)source.Height, 0.01);
    }

    [AvaloniaFact]
    public void From_PastedSvgDrawing_TakesTheSvgsAspectRatio()
    {
        var tab = SvgFallbackTests.CreateTab(new ImageModel
        {
            Image = SvgFallbackTests.Drawing(), SvgSourcePath = _path, ImageType = ImageType.Svg
        });

        using var source = PrintSource.From(tab);

        Assert.NotNull(source);
        Assert.Equal(2, source.Width / (double)source.Height, 0.01);
    }
}
