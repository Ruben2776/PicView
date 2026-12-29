#if WINDOWS
using System.Runtime.InteropServices;
using PicView.Core.WindowsNT.Printing;

namespace PicView.Tests.Print;

public class Win32PrintTests
{
    private const int PaperNameLength = 64;

    [Fact]
    public void ReadPaperName_LeftoverCharactersAfterTerminator_ReturnsOnlyTheName()
    {
        // A driver that writes only the name and its terminator leaves the rest of the entry as it was
        var names = ReadPaperNames(Entry("A0\0", '\u8987'), Entry("A4 (210 x 297 mm)\0", 'x'));

        Assert.Equal(["A0", "A4 (210 x 297 mm)"], names);
    }

    [Fact]
    public void ReadPaperName_ZeroFilledEntry_ReturnsTheName()
    {
        var names = ReadPaperNames(Entry("Letter\0", '\0'), Entry("Legal  \0", '\0'), Entry("\0", '\0'));

        Assert.Equal(["Letter", "Legal", ""], names);
    }

    [Fact]
    public void ReadPaperName_NameFillsTheEntry_StopsBeforeTheNextEntry()
    {
        var longName = new string('B', PaperNameLength);

        var names = ReadPaperNames(longName, Entry("A5\0", '\0'));

        Assert.Equal([longName, "A5"], names);
    }

    private static string Entry(string text, char leftover) => text.PadRight(PaperNameLength, leftover);

    /// <summary>
    /// Lays the entries out as DC_PAPERNAMES does, and reads each one back.
    /// </summary>
    private static string[] ReadPaperNames(params string[] entries)
    {
        var characters = string.Concat(entries).ToCharArray();
        var buffer = Marshal.AllocHGlobal(characters.Length * sizeof(char));
        try
        {
            Marshal.Copy(characters, 0, buffer, characters.Length);
            return Enumerable.Range(0, entries.Length).Select(i => Win32Print.ReadPaperName(buffer, i)).ToArray();
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
    }
}
#endif
