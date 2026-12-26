using PicView.Avalonia.Panorama;
using PicView.Core.Models;
using PicView.Core.Panorama;
using SkiaSharp;

namespace PicView.Tests.Panorama;

/// <summary>
/// The session owns the sphere's Closed, Opening and Open states: each open has its own token, a stale load never
/// shows or closes a newer one, and the texture a load makes is released exactly once.
/// </summary>
public class PanoramaSessionTests
{
    private static readonly PanoramaInfo GPano = new()
    {
        Source = PanoramaSource.XmpMetadata,
        Width = 4,
        Height = 2,
        FullWidth = 4,
        FullHeight = 2
    };

    private static readonly PanoramaInfo Shape = GPano with { Source = PanoramaSource.AspectRatio };

    [Fact]
    public async Task Toggle_Closed_OpensAndShows()
    {
        var host = new FakeHost();
        using var session = new PanoramaSession(host);
        var a = Model("a.jpg");

        var opening = session.ToggleAsync(Context(a));
        var texture = host.Complete(0);
        await opening;

        Assert.Equal([PanoramaState.Opening, PanoramaState.Open], host.States);
        Assert.Equal(1, host.ShowCount);
        Assert.Equal(PanoramaState.Open, session.State);
        Assert.Same(a, session.Model);
        Assert.True(IsAlive(texture));
    }

    [Fact]
    public async Task Toggle_WhileOpening_CancelsAndDeclines()
    {
        var host = new FakeHost();
        using var session = new PanoramaSession(host);
        var a = Model("a.jpg");

        var opening = session.ToggleAsync(Context(a));
        await session.ToggleAsync(Context(a));
        var texture = host.Complete(0);
        await opening;

        Assert.True(host.Tokens[0].IsCancellationRequested);
        Assert.Equal(0, host.ShowCount);
        Assert.Equal(PanoramaState.Closed, session.State);
        Assert.False(IsAlive(texture));

        await session.ShownAsync(Context(a));

        Assert.Equal(PanoramaState.Closed, session.State);
        Assert.Equal(1, host.LoadCount);
    }

    [Fact]
    public async Task Toggle_Open_ClosesAndDeclines()
    {
        var host = new FakeHost();
        using var session = new PanoramaSession(host);
        var a = Model("a.jpg");
        var opening = session.ToggleAsync(Context(a));
        var texture = host.Complete(0);
        await opening;

        await session.ToggleAsync(Context(a));

        Assert.Equal(PanoramaState.Closed, session.State);
        Assert.Equal(1, host.HideCount);
        Assert.False(IsAlive(texture));

        await session.ShownAsync(Context(a));

        Assert.Equal(PanoramaState.Closed, session.State);
        Assert.Equal(1, host.LoadCount);
    }

    [Fact]
    public async Task CloseByUser_WhileOpening_CancelsAndDeclines()
    {
        var host = new FakeHost();
        using var session = new PanoramaSession(host);
        var a = Model("a.jpg");

        var opening = session.ShownAsync(Context(a));
        session.CloseByUser();
        var texture = host.Complete(0);
        await opening;

        Assert.True(host.Tokens[0].IsCancellationRequested);
        Assert.Equal(0, host.ShowCount);
        Assert.Equal(PanoramaState.Closed, session.State);
        Assert.False(IsAlive(texture));

        await session.ShownAsync(Context(a));

        Assert.Equal(PanoramaState.Closed, session.State);
        Assert.Equal(1, host.LoadCount);
    }

    [Fact]
    public async Task OnShown_ModelChangesWhileOpening_CancelsAndNeverShows()
    {
        var host = new FakeHost();
        using var session = new PanoramaSession(host);
        var a = Model("a.jpg");
        var b = Model("b.jpg", panorama: null);

        var opening = session.ShownAsync(Context(a));
        await session.ShownAsync(Context(b));
        var texture = host.Complete(0);
        await opening;

        Assert.True(host.Tokens[0].IsCancellationRequested);
        Assert.Equal(0, host.ShowCount);
        Assert.Equal(PanoramaState.Closed, session.State);
        Assert.Null(session.Model);
        Assert.False(IsAlive(texture));
        Assert.Equal(1, host.LoadCount);
    }

    [Fact]
    public async Task OnShown_CannotShowWhileOpening_CancelsAndNeverShows()
    {
        var host = new FakeHost();
        using var session = new PanoramaSession(host);
        var a = Model("a.jpg");

        var opening = session.ShownAsync(Context(a));
        host.CanShow = false;
        await session.ShownAsync(Context(a, canShow: false));
        var texture = host.Complete(0);
        await opening;

        Assert.True(host.Tokens[0].IsCancellationRequested);
        Assert.Equal(0, host.ShowCount);
        Assert.Equal(PanoramaState.Closed, session.State);
        Assert.False(IsAlive(texture));
    }

    [Fact]
    public async Task Load_CompletesWhenHostCannotShow_ReleasesTexture()
    {
        var host = new FakeHost();
        using var session = new PanoramaSession(host);
        var a = Model("a.jpg");

        var opening = session.ToggleAsync(Context(a));
        host.CanShow = false;
        var texture = host.Complete(0);
        await opening;

        Assert.Equal(0, host.ShowCount);
        Assert.Equal(PanoramaState.Closed, session.State);
        Assert.Equal([PanoramaState.Opening, PanoramaState.Closed], host.States);
        Assert.False(IsAlive(texture));
    }

    [Fact]
    public async Task OnShown_OtherModelWhileOpen_ClosesThenAutoOpensGPano()
    {
        var host = new FakeHost();
        using var session = new PanoramaSession(host);
        var a = Model("a.jpg");
        var b = Model("b.jpg");
        var opening = session.ShownAsync(Context(a));
        var first = host.Complete(0);
        await opening;

        var reopening = session.ShownAsync(Context(b));

        Assert.Equal(1, host.HideCount);
        Assert.False(IsAlive(first));
        Assert.Equal(PanoramaState.Opening, session.State);
        Assert.Same(b, session.Model);

        var second = host.Complete(1);
        await reopening;

        Assert.Equal(PanoramaState.Open, session.State);
        Assert.Equal(2, host.ShowCount);
        Assert.Same(second, host.Shown);
        Assert.True(IsAlive(second));
        Assert.Equal(
            [PanoramaState.Opening, PanoramaState.Open, PanoramaState.Closed, PanoramaState.Opening, PanoramaState.Open],
            host.States);
    }

    [Fact]
    public async Task OnShown_CannotShow_Closes()
    {
        var host = new FakeHost();
        using var session = new PanoramaSession(host);
        var a = Model("a.jpg");
        var opening = session.ShownAsync(Context(a));
        var texture = host.Complete(0);
        await opening;

        await session.ShownAsync(Context(a, canShow: false));

        Assert.Equal(PanoramaState.Closed, session.State);
        Assert.Equal(1, host.HideCount);
        Assert.Equal(1, host.LoadCount);
        Assert.False(IsAlive(texture));
    }

    [Fact]
    public async Task OnShown_DeclinedPath_StaysClosedUntilAnotherImage()
    {
        var host = new FakeHost();
        using var session = new PanoramaSession(host);
        var a = Model("a.jpg");
        var b = Model("b.jpg", panorama: null);
        var opening = session.ShownAsync(Context(a));
        host.Complete(0);
        await opening;
        session.CloseByUser();

        await session.ShownAsync(Context(a));
        Assert.Equal(PanoramaState.Closed, session.State);

        await session.ShownAsync(Context(b));
        Assert.Equal(PanoramaState.Closed, session.State);

        var reopening = session.ShownAsync(Context(a));
        host.Complete(1);
        await reopening;

        Assert.Equal(2, host.LoadCount);
        Assert.Equal(PanoramaState.Open, session.State);
    }

    [Fact]
    public async Task Toggle_DeclinedPath_TakesBackTheRefusal()
    {
        var host = new FakeHost();
        using var session = new PanoramaSession(host);
        var a = Model("a.jpg");
        var opening = session.ShownAsync(Context(a));
        host.Complete(0);
        await opening;
        session.CloseByUser();

        // Opened again by hand, then closed by the system, as leaving the tab does
        var toggling = session.ToggleAsync(Context(a));
        host.Complete(1);
        await toggling;
        await session.ShownAsync(Context(a, canShow: false));
        Assert.Equal(PanoramaState.Closed, session.State);

        var reopening = session.ShownAsync(Context(a));
        Assert.Equal(3, host.LoadCount);
        host.Complete(2);
        await reopening;

        Assert.Equal(PanoramaState.Open, session.State);
    }

    [Fact]
    public async Task OnShown_ClosedBySystem_ReopensGPano()
    {
        var host = new FakeHost();
        using var session = new PanoramaSession(host);
        var a = Model("a.jpg");
        var opening = session.ShownAsync(Context(a));
        host.Complete(0);
        await opening;

        await session.ShownAsync(Context(a, canShow: false));
        Assert.Equal(PanoramaState.Closed, session.State);

        var reopening = session.ShownAsync(Context(a));
        host.Complete(1);
        await reopening;

        Assert.Equal(2, host.LoadCount);
        Assert.Equal(PanoramaState.Open, session.State);
    }

    [Fact]
    public async Task OnShown_AspectRatioOnly_DoesNotAutoOpen()
    {
        var host = new FakeHost();
        using var session = new PanoramaSession(host);

        await session.ShownAsync(Context(Model("a.jpg", Shape)));

        Assert.Equal(0, host.LoadCount);
        Assert.Equal(PanoramaState.Closed, session.State);
        Assert.Empty(host.States);
    }

    [Fact]
    public async Task OnShown_SameModelWhileOpening_LoadsOnce()
    {
        var host = new FakeHost();
        using var session = new PanoramaSession(host);
        var a = Model("a.jpg");

        var opening = session.ShownAsync(Context(a));
        await session.ShownAsync(Context(a));
        host.Complete(0);
        await opening;

        Assert.Equal(1, host.LoadCount);
        Assert.Equal(1, host.ShowCount);
        Assert.Equal(PanoramaState.Open, session.State);

        await session.ShownAsync(Context(a));

        Assert.Equal(1, host.LoadCount);
        Assert.Equal(0, host.HideCount);
        Assert.Equal(PanoramaState.Open, session.State);
    }

    [Theory]
    [InlineData(StaleEnd.Texture)]
    [InlineData(StaleEnd.Cancelled)]
    [InlineData(StaleEnd.Faulted)]
    public async Task Toggle_CancelThenReopen_StaleLoadDoesNotCloseNewOpen(StaleEnd end)
    {
        var host = new FakeHost();
        using var session = new PanoramaSession(host);
        var a = Model("a.jpg");

        var first = session.ToggleAsync(Context(a));
        await session.ToggleAsync(Context(a));
        var second = session.ToggleAsync(Context(a));
        PanoramaTexture? stale = null;
        switch (end)
        {
            case StaleEnd.Texture:
                stale = host.Complete(0);
                break;
            case StaleEnd.Cancelled:
                host.Loads[0].SetCanceled(host.Tokens[0]);
                break;
            case StaleEnd.Faulted:
                host.Loads[0].SetException(new InvalidOperationException("The copy failed."));
                break;
        }

        await first;

        Assert.Equal(PanoramaState.Opening, session.State);
        Assert.Same(a, session.Model);
        Assert.False(host.Tokens[1].IsCancellationRequested);

        var texture = host.Complete(1);
        await second;

        Assert.Equal(1, host.ShowCount);
        Assert.Same(texture, host.Shown);
        Assert.Equal(PanoramaState.Open, session.State);
        if (stale is not null)
        {
            Assert.False(IsAlive(stale));
        }
    }

    [Fact]
    public async Task StateChanged_Opening_ReportedBeforeLoadCompletes()
    {
        var host = new FakeHost();
        using var session = new PanoramaSession(host);

        var opening = session.ToggleAsync(Context(Model("a.jpg")));

        Assert.Equal([PanoramaState.Opening], host.States);
        Assert.Equal(PanoramaState.Opening, session.State);

        host.Complete(0);
        await opening;
    }

    [Fact]
    public async Task Load_ReturnsNull_StaysClosed()
    {
        var host = new FakeHost();
        using var session = new PanoramaSession(host);

        var opening = session.ToggleAsync(Context(Model("a.jpg")));
        host.Loads[0].SetResult(null);
        await opening;

        Assert.Equal(0, host.ShowCount);
        Assert.Equal(PanoramaState.Closed, session.State);
        Assert.Null(session.Model);
        Assert.Equal([PanoramaState.Opening, PanoramaState.Closed], host.States);
    }

    [Fact]
    public async Task Dispose_WhileOpen_HidesAndReportsClosed()
    {
        var host = new FakeHost();
        var session = new PanoramaSession(host);
        var opening = session.ToggleAsync(Context(Model("a.jpg")));
        var texture = host.Complete(0);
        await opening;

        session.Dispose();

        Assert.Equal(1, host.HideCount);
        Assert.Equal(PanoramaState.Closed, host.States[^1]);
        Assert.False(IsAlive(texture));
    }

    [Fact]
    public async Task Dispose_WhileOpening_CancelsAndReportsClosed()
    {
        var host = new FakeHost();
        var session = new PanoramaSession(host);
        var opening = session.ToggleAsync(Context(Model("a.jpg")));

        session.Dispose();
        var texture = host.Complete(0);
        await opening;

        Assert.True(host.Tokens[0].IsCancellationRequested);
        Assert.Equal(0, host.ShowCount);
        Assert.Equal([PanoramaState.Opening, PanoramaState.Closed], host.States);
        Assert.False(IsAlive(texture));
    }

    public enum StaleEnd
    {
        Texture,
        Cancelled,
        Faulted
    }

    private static ImageModel Model(string name, PanoramaInfo? panorama) => new()
    {
        FileInfo = new FileInfo(name),
        Panorama = panorama
    };

    private static ImageModel Model(string name) => Model(name, GPano);

    private static PanoramaContext Context(ImageModel model, bool canShow = true, bool autoOpen = true) =>
        new(model, canShow, autoOpen);

    private static bool IsAlive(PanoramaTexture texture) => texture.Image.Handle != IntPtr.Zero;

    private sealed class FakeHost : IPanoramaHost
    {
        public List<TaskCompletionSource<PanoramaTexture?>> Loads { get; } = [];

        public List<CancellationToken> Tokens { get; } = [];

        public List<PanoramaState> States { get; } = [];

        public int LoadCount => Loads.Count;

        public int ShowCount { get; private set; }

        public int HideCount { get; private set; }

        public bool CanShow { get; set; } = true;

        public PanoramaTexture? Shown { get; private set; }

        /// <summary>Completes load <paramref name="index"/> with a new texture, which the session then owns.</summary>
        public PanoramaTexture Complete(int index)
        {
            var texture = new PanoramaTexture(SKImage.Create(new SKImageInfo(4, 2)), GPano);
            Loads[index].SetResult(texture);
            return texture;
        }

        Task<PanoramaTexture?> IPanoramaHost.LoadAsync(ImageModel model, CancellationToken token)
        {
            var load = new TaskCompletionSource<PanoramaTexture?>();
            Loads.Add(load);
            Tokens.Add(token);
            return load.Task;
        }

        bool IPanoramaHost.CanShow(ImageModel model) => CanShow;

        void IPanoramaHost.Show(PanoramaTexture texture)
        {
            ShowCount++;
            Shown = texture.Acquire();
        }

        void IPanoramaHost.Hide()
        {
            HideCount++;
            Shown?.Release();
            Shown = null;
        }

        void IPanoramaHost.StateChanged(PanoramaState state) => States.Add(state);
    }
}
