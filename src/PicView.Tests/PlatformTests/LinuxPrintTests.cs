#if LINUX
using PicView.Core.Linux.Printing;
using PicView.Core.Printing;

namespace PicView.Tests.PlatformTests;

public class LinuxPrintTests
{
    [Fact]
    public void ParsePageSizes_ExtractsPageSizeOptionsInOrderAndDeduplicates()
    {
        var ppd = """
            *PPD-Adobe: "4.3"
            *OpenUI *PageSize/Media Size: PickOne
            *OrderDependency: 10 AnySetup *PageSize
            *DefaultPageSize: A4
            *PageSize A4/A4: "<</PageSize[595.28 841.89]>>setpagedevice"
            *PageSize Letter/Letter: "<</PageSize[612 792]>>setpagedevice"
            *PageSize "Legal"/Legal: "<</PageSize[612 1008]>>setpagedevice"
            *PageSize 4x6/4x6: "<</PageSize[288 432]>>setpagedevice"
            *PageSize A4/Duplicate: "<</PageSize[595.28 841.89]>>setpagedevice"
            *PageSize Custom/Custom: "<</PageSize[0 0]>>setpagedevice"
            *CloseUI: *PageSize
            *PageRegion A4/A4: "<</PageSize[595.28 841.89]>>setpagedevice"
            *PageSizeRelatedKeyword: something
            # *PageSize Commented/out: ignored
            """.Split('\n');

        var sizes = CupsPaperQuery.ParsePageSizes(ppd);

        Assert.Equal(["A4", "Letter", "Legal", "4x6"], sizes);
    }

    [Fact]
    public void ParsePageSizes_NoPageSizeOptions_ReturnsEmpty()
    {
        Assert.Empty(CupsPaperQuery.ParsePageSizes(["*PPD-Adobe: \"4.3\"", "*PageRegion A4/A4: x"]));
    }

    [Fact]
    public void GetPaperSizes_EmptyPrinterName_ReturnsKnownSizes()
    {
        var sizes = CupsPaperQuery.GetPaperSizes(string.Empty);

        Assert.Equal(PaperSizeHelper.GetAllNames(), sizes);
    }

    [Fact]
    public void Print_EmptyInputs_ReturnsFalse()
    {
        Assert.False(LinuxPrint.Print(string.Empty, "/tmp/file.pdf", "Title", 1));
        Assert.False(LinuxPrint.Print("printer", string.Empty, "Title", 1));
    }
}
#endif