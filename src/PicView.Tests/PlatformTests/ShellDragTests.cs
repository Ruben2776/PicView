#if WINDOWS
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Text;
using PicView.Core.DragAndDrop;
using PicView.Core.WindowsNT.DragAndDrop;

namespace PicView.Tests.PlatformTests;

/// <summary>
/// What a Gallery Item Drag gives other programs on Windows. The drag itself needs a mouse button held down.
/// </summary>
public sealed class ShellDragTests : IDisposable
{
    private const short CfHdrop = 15;
    private const int Ok = 0;

    private readonly string _folder = Directory.CreateTempSubdirectory("PicViewShellDrag").FullName;

    public void Dispose() => Directory.Delete(_folder, true);

    [Fact]
    public void DataObject_OfAFile_HoldsThatFileAlone()
    {
        var path = WriteFile("ü # 1.jpg");

        OnUiLikeThread(() =>
        {
            Assert.True(ShellDrag.TryCreateDataObject(path, out var pointer));
            var data = (IDataObject)Marshal.GetObjectForIUnknown(pointer);
            Marshal.Release(pointer);
            var format = Format(CfHdrop);
            data.GetData(ref format, out var medium);
            var name = new StringBuilder(1024);

            Assert.Equal(1u, DragQueryFile(medium.unionmember, uint.MaxValue, null, 0));
            DragQueryFile(medium.unionmember, 0, name, (uint)name.Capacity);
            Assert.Equal(path, name.ToString());
        });
    }

    [Fact]
    public void DataObject_OfAMissingFile_IsNotMade() =>
        Assert.False(ShellDrag.TryCreateDataObject(Path.Combine(_folder, "missing.jpg"), out _));

    [Fact]
    public void TrySetImage_GivesTheDataObjectTheImage()
    {
        var path = WriteFile("a.jpg");
        var image = new DragImage(new byte[8 * 4 * 4], 8, 4, 2, 1, 1);

        OnUiLikeThread(() =>
        {
            Assert.True(ShellDrag.TryCreateDataObject(path, out var pointer));
            var data = (IDataObject)Marshal.GetObjectForIUnknown(pointer);
            var bits = Format(unchecked((short)RegisterClipboardFormat("DragImageBits")));
            Assert.NotEqual(Ok, data.QueryGetData(ref bits));

            Assert.True(ShellDrag.TrySetImage(pointer, image));

            Marshal.Release(pointer);
            Assert.Equal(Ok, data.QueryGetData(ref bits));
        });
    }

    // The shell multiplies the colors by the alpha itself, so an image that already is would come out too dark. It also
    // shows no more than three quarters of what the alpha says, which 128 of 255 is with 171
    [Fact]
    public void ToShell_UndoesTheMultiplicationByTheAlpha_AndMakesUpForWhatTheShellTakesOff()
    {
        byte[] pixels = [0, 64, 128, 128, 10, 20, 30, 255, 0, 0, 0, 0];

        ShellDrag.ToShell(pixels, pixels);

        Assert.Equal<byte>([0, 128, 255, 171, 10, 20, 30, 255, 0, 0, 0, 0], pixels);
    }

    [Theory]
    [InlineData(false, 1u, ShellDragSource.Ok)] // The left button is held
    [InlineData(false, 5u, ShellDragSource.Ok)] // Shift as well
    [InlineData(false, 0u, ShellDragSource.Drop)]
    [InlineData(true, 1u, ShellDragSource.Cancel)]
    public void QueryContinueDrag_GoesOnUntilTheButtonIsReleasedOrEscape(bool isEscapePressed, uint keys, int expected) =>
        WithSource((source, _) => Assert.Equal(expected, source.QueryContinueDrag(isEscapePressed, keys)));

    // As over PicView, where every drag starts. Only Explorer and some others show the image themselves
    [Fact]
    public void GiveFeedback_OverAWindowThatShowsNoImage_ShowsItUntilThePointerLeaves() =>
        WithSource((source, _) =>
        {
            source.DragEnterTarget(0);
            source.GiveFeedback(0);
            Assert.True(source.IsImageShown);

            source.DragLeaveTarget();
            Assert.False(source.IsImageShown);
        });

    // Or there would be two of them
    [Fact]
    public void GiveFeedback_OverAWindowThatShowsTheImage_LeavesItToThatWindow() =>
        WithSource((source, data) =>
        {
            using var target = new ShellDragSource(0, data);
            target.GiveFeedback(1);

            source.GiveFeedback(1);
            Assert.False(source.IsImageShown);

            target.DragLeaveTarget();
            source.GiveFeedback(1);
            Assert.True(source.IsImageShown);
        });

    // Explorer writes "Copy to Pictures" next to the image. Most windows write nothing, and there the pointer has to tell
    [Theory]
    [InlineData(null, false)]
    [InlineData(-1, false)] // What Explorer leaves behind
    [InlineData(1, true)]
    public void GiveFeedback_LeavesThePointerPlain_OnlyWhenTheWindowSaysWhatADropDoes(int? description, bool isPlain) =>
        WithSource((source, pointer) =>
        {
            if (description is { } kind)
            {
                Describe(pointer, kind);
            }

            Assert.Equal(isPlain ? ShellDragSource.Ok : ShellDragSource.UseDefaultCursors, source.GiveFeedback(1));
        });

    [Theory]
    [InlineData(false, 0u)]
    [InlineData(true, 1u)]
    public void QueryContinueDrag_AtTheEnd_TakesTheImageAway(bool isEscapePressed, uint keys) =>
        WithSource((source, _) =>
        {
            source.GiveFeedback(0);
            Assert.True(source.IsImageShown);

            source.QueryContinueDrag(isEscapePressed, keys);

            Assert.False(source.IsImageShown);
        });

    // Gives the data object a DROPDESCRIPTION: a kind and two texts of 260 characters
    private static void Describe(nint pointer, int kind)
    {
        var data = (IDataObject)Marshal.GetObjectForIUnknown(pointer);
        var format = Format(unchecked((short)RegisterClipboardFormat("DropDescription")));
        var memory = Marshal.AllocHGlobal(4 + 2 * 260 * 2);
        Marshal.Copy(new byte[4 + 2 * 260 * 2], 0, memory, 4 + 2 * 260 * 2);
        Marshal.WriteInt32(memory, kind);
        var medium = new STGMEDIUM { tymed = TYMED.TYMED_HGLOBAL, unionmember = memory };
        data.SetData(ref format, ref medium, true);
    }

    private void WithSource(Action<ShellDragSource, nint> test)
    {
        var path = WriteFile("a.jpg");
        OnUiLikeThread(() =>
        {
            Assert.True(ShellDrag.TryCreateDataObject(path, out var data));
            Assert.True(ShellDrag.TrySetImage(data, new DragImage(new byte[8 * 4 * 4], 8, 4, 2, 1, 1)));
            using (var source = new ShellDragSource(0, data))
            {
                test(source, data);
            }

            Marshal.Release(data);
        });
    }

    private string WriteFile(string name)
    {
        var path = Path.Combine(_folder, name);
        File.WriteAllBytes(path, [1]);
        return path;
    }

    private static FORMATETC Format(short format) => new()
    {
        cfFormat = format, dwAspect = DVASPECT.DVASPECT_CONTENT, lindex = -1, tymed = TYMED.TYMED_HGLOBAL
    };

    // The shell's objects need the single-threaded apartment with OLE that Avalonia's UI thread is
    private static void OnUiLikeThread(Action test)
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            _ = OleInitialize(0);
            try
            {
                test();
            }
            catch (Exception e)
            {
                failure = e;
            }
            finally
            {
                OleUninitialize();
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        Assert.Null(failure);
    }

    [DllImport("ole32.dll")]
    private static extern int OleInitialize(nint reserved);

    [DllImport("ole32.dll")]
    private static extern void OleUninitialize();

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern uint RegisterClipboardFormat(string name);

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern uint DragQueryFile(nint drop, uint index, StringBuilder? name, uint length);
}
#endif
