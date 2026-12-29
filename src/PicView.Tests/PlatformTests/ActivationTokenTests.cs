#if LINUX
using PicView.Core.Linux.Windows;

namespace PicView.Tests.PlatformTests;

public class ActivationTokenTests : IDisposable
{
    // Not ActivationToken's own name for it: this is what desktops set
    private const string Variable = "XDG_ACTIVATION_TOKEN";

    private readonly string? _before = Environment.GetEnvironmentVariable(Variable);

    public void Dispose() => Environment.SetEnvironmentVariable(Variable, _before);

    [Fact]
    public void Take_StartedWithAToken_ReturnsItAndKeepsItFromTheProgramsPicViewStarts()
    {
        Environment.SetEnvironmentVariable(Variable, "gnome-shell/PicView/1234_TIME5678");

        Assert.Equal("gnome-shell/PicView/1234_TIME5678", ActivationToken.Take());

        Assert.Null(Environment.GetEnvironmentVariable(Variable));
        Assert.Null(ActivationToken.Take());
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public void Take_StartedWithoutAToken_ReturnsNone(string? value)
    {
        Environment.SetEnvironmentVariable(Variable, value);

        Assert.Null(ActivationToken.Take());
    }
}
#endif
