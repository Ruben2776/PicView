using PicView.Core.FileSorting;

namespace PicView.Tests.FileSorting;

public class NaturalStringComparerTests
{
    [Theory]
    // Numbers by value, not by character
    [InlineData("img2.jpg", "img10.jpg", -1)]
    [InlineData("img10.jpg", "img2.jpg", 1)]
    [InlineData("968.png", "9681.png", -1)]
    [InlineData("969.png", "968.png", 1)]
    // Each number in the name in turn
    [InlineData("ch2_p10.jpg", "ch10_p2.jpg", -1)]
    [InlineData("ch2_p10.jpg", "ch2_p9.jpg", 1)]
    // Leading zeros do not count toward the value, and the shorter name goes first when the values are the same
    [InlineData("img002.jpg", "img10.jpg", -1)]
    [InlineData("img0010.jpg", "img9.jpg", 1)]
    [InlineData("img1.jpg", "img01.jpg", -1)]
    [InlineData("img000.jpg", "img0.jpg", 1)]
    [InlineData("img0.jpg", "img1.jpg", -1)]
    // Longer than any integer type holds
    [InlineData("99999999999999999999999998", "99999999999999999999999999", -1)]
    [InlineData("100000000000000000000000000", "99999999999999999999999999", 1)]
    // Letters ignoring case first, then by case
    [InlineData("a.jpg", "B.jpg", -1)]
    [InlineData("A.jpg", "a.jpg", -1)]
    // A digit against a letter goes by character
    [InlineData("img1.jpg", "imga.jpg", -1)]
    [InlineData("img", "img1", -1)]
    [InlineData("", "a", -1)]
    [InlineData("", "", 0)]
    [InlineData("img01.jpg", "img01.jpg", 0)]
    // Digits other than 0 to 9 are digits too, and only 0 is a leading zero
    [InlineData("\u0661\u0662", "\u0663", 1)]
    [InlineData("\u0660\u0661", "\u0662", 1)]
    [InlineData(null, "a", -1)]
    [InlineData("a", null, 1)]
    [InlineData(null, null, 0)]
    public void Compare_OrdersNames(string? a, string? b, int expected)
    {
        Assert.Equal(expected, Math.Sign(NaturalStringComparer.Compare(a, b)));
        Assert.Equal(-expected, Math.Sign(NaturalStringComparer.Compare(b, a)));
    }

    [Fact]
    public void Compare_NamesWithNumbers_AllocatesNothing()
    {
        const string a = "IMG_20260117_000123.jpg";
        const string b = "IMG_20260117_000124.jpg";
        var result = NaturalStringComparer.Compare(a, b);

        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 100; i++)
        {
            result += NaturalStringComparer.Compare(a, b);
        }

        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
        Assert.Equal(-101, result);
    }
}
