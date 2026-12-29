using PicView.Core.FileAssociations;

namespace PicView.Tests.FileTests;

public class FileTypeGroupHelperTests
{
    private static List<FileTypeItem> AllFileTypes() =>
        FileTypeGroupHelper.GetFileTypes().SelectMany(group => group.FileTypes).ToList();

    [Fact]
    public void GetFileTypes_EachExtension_HasItsOwnEntryWithNoDuplicates()
    {
        var items = AllFileTypes();

        Assert.All(items, item =>
        {
            Assert.NotEmpty(item.Extensions);
            Assert.All(item.Extensions, extension =>
            {
                Assert.StartsWith(".", extension);
                Assert.DoesNotContain(',', extension);
                Assert.DoesNotContain(' ', extension);
            });
        });

        var extensions = items.SelectMany(item => item.Extensions).ToList();
        Assert.Equal(extensions.Count, extensions.Distinct(StringComparer.OrdinalIgnoreCase).Count());
    }

    [Fact]
    public void GetFileTypes_CombinedAndDuplicateFormats_StayUsable()
    {
        var items = AllFileTypes();
        var extensions = items.SelectMany(item => item.Extensions).ToHashSet(StringComparer.OrdinalIgnoreCase);

        foreach (var extension in new[] { ".cr2", ".cr3", ".crw", ".cbr", ".cbz", ".cb7", ".nef", ".dcr", ".kdc" })
        {
            Assert.Contains(extension, extensions);
        }

        Assert.Single(items, item => item.Extensions.Contains(".nef", StringComparer.OrdinalIgnoreCase));
        Assert.Single(items, item => item.Extensions.Contains(".dcr", StringComparer.OrdinalIgnoreCase));
    }
}