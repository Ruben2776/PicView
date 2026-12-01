using PicView.Core.ToolWindows;
using Xunit;

namespace PicView.Tests.ToolWindows;

public class ToolWindowDockingTests
{
    [Fact]
    public void OpensAs_RememberedWindowed_StaysWindowed()
    {
        var mode = ToolWindowDocking.OpensAs(ToolWindowMode.Windowed, null, new HashSet<ToolWindowEdge>());

        Assert.Equal(ToolWindowMode.Windowed, mode);
    }

    [Fact]
    public void OpensAs_RememberedFloating_StaysFloating()
    {
        var mode = ToolWindowDocking.OpensAs(ToolWindowMode.Floating, null, new HashSet<ToolWindowEdge>());

        Assert.Equal(ToolWindowMode.Floating, mode);
    }

    [Fact]
    public void OpensAs_RememberedDockedAtFreeEdge_OpensDocked()
    {
        var mode = ToolWindowDocking.OpensAs(ToolWindowMode.Docked, ToolWindowEdge.Right, new HashSet<ToolWindowEdge>());

        Assert.Equal(ToolWindowMode.Docked, mode);
    }

    [Fact]
    public void OpensAs_RememberedDockedAtTakenEdge_OpensWindowed()
    {
        var taken = new HashSet<ToolWindowEdge> { ToolWindowEdge.Right };

        var mode = ToolWindowDocking.OpensAs(ToolWindowMode.Docked, ToolWindowEdge.Right, taken);

        Assert.Equal(ToolWindowMode.Windowed, mode);
    }

    [Fact]
    public void OpensAs_RememberedDockedWithoutEdge_OpensDocked()
    {
        var mode = ToolWindowDocking.OpensAs(ToolWindowMode.Docked, null, new HashSet<ToolWindowEdge>());

        Assert.Equal(ToolWindowMode.Docked, mode);
    }

    [Fact]
    public void CanDockTo_FreeEdge_IsAllowed()
    {
        Assert.True(ToolWindowDocking.CanDockTo(ToolWindowEdge.Left, new HashSet<ToolWindowEdge>(), null));
    }

    [Fact]
    public void CanDockTo_TakenEdge_IsRefused()
    {
        var taken = new HashSet<ToolWindowEdge> { ToolWindowEdge.Left };

        Assert.False(ToolWindowDocking.CanDockTo(ToolWindowEdge.Left, taken, null));
    }

    [Fact]
    public void CanDockTo_EdgeItAlreadyHolds_IsAllowed()
    {
        var taken = new HashSet<ToolWindowEdge> { ToolWindowEdge.Left };

        Assert.True(ToolWindowDocking.CanDockTo(ToolWindowEdge.Left, taken, ToolWindowEdge.Left));
    }

    [Fact]
    public void ReservedExtent_WithinBounds_IsUnchanged()
    {
        Assert.Equal(300d, ToolWindowDocking.ReservedExtent(300, 200, 800));
    }

    [Fact]
    public void ReservedExtent_BelowMinimum_IsRaised()
    {
        Assert.Equal(200d, ToolWindowDocking.ReservedExtent(50, 200, 800));
    }

    [Fact]
    public void ReservedExtent_AboveMaximum_IsLowered()
    {
        Assert.Equal(800d, ToolWindowDocking.ReservedExtent(2000, 200, 800));
    }

    [Fact]
    public void ReservedExtent_MaximumBelowMinimum_UsesMinimum()
    {
        Assert.Equal(200d, ToolWindowDocking.ReservedExtent(300, 200, 100));
    }
}
