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
    public void DockTargetAt_InsideLeftBand_ReturnsLeft()
    {
        var target = ToolWindowDocking.DockTargetAt(20, 300, 1000, 800, 40, new HashSet<ToolWindowEdge>(), null);

        Assert.Equal(ToolWindowEdge.Left, target);
    }

    [Fact]
    public void DockTargetAt_InsideTopBand_ReturnsTop()
    {
        var target = ToolWindowDocking.DockTargetAt(500, 10, 1000, 800, 40, new HashSet<ToolWindowEdge>(), null);

        Assert.Equal(ToolWindowEdge.Top, target);
    }

    [Fact]
    public void DockTargetAt_InsideRightBand_ReturnsRight()
    {
        var target = ToolWindowDocking.DockTargetAt(970, 300, 1000, 800, 40, new HashSet<ToolWindowEdge>(), null);

        Assert.Equal(ToolWindowEdge.Right, target);
    }

    [Fact]
    public void DockTargetAt_InsideBottomBand_ReturnsBottom()
    {
        var target = ToolWindowDocking.DockTargetAt(500, 790, 1000, 800, 40, new HashSet<ToolWindowEdge>(), null);

        Assert.Equal(ToolWindowEdge.Bottom, target);
    }

    [Fact]
    public void DockTargetAt_CenterOfWindow_ReturnsNull()
    {
        var target = ToolWindowDocking.DockTargetAt(500, 400, 1000, 800, 40, new HashSet<ToolWindowEdge>(), null);

        Assert.Null(target);
    }

    [Fact]
    public void DockTargetAt_OutsideWindow_ReturnsNull()
    {
        var target = ToolWindowDocking.DockTargetAt(-5, 400, 1000, 800, 40, new HashSet<ToolWindowEdge>(), null);

        Assert.Null(target);
    }

    [Fact]
    public void DockTargetAt_TakenEdge_IsRefused()
    {
        var taken = new HashSet<ToolWindowEdge> { ToolWindowEdge.Left };

        var target = ToolWindowDocking.DockTargetAt(20, 300, 1000, 800, 40, taken, null);

        Assert.Null(target);
    }

    [Fact]
    public void DockTargetAt_CornerWithTakenEdge_PicksFreeEdge()
    {
        var taken = new HashSet<ToolWindowEdge> { ToolWindowEdge.Left };

        var target = ToolWindowDocking.DockTargetAt(10, 10, 1000, 800, 40, taken, null);

        Assert.Equal(ToolWindowEdge.Top, target);
    }

    [Fact]
    public void DockTargetAt_CornerWithoutTaken_PicksNearestEdge()
    {
        var target = ToolWindowDocking.DockTargetAt(30, 10, 1000, 800, 40, new HashSet<ToolWindowEdge>(), null);

        Assert.Equal(ToolWindowEdge.Top, target);
    }

    [Fact]
    public void DockTargetAt_EdgeItAlreadyHolds_IsAllowed()
    {
        var taken = new HashSet<ToolWindowEdge> { ToolWindowEdge.Left };

        var target = ToolWindowDocking.DockTargetAt(20, 300, 1000, 800, 40, taken, ToolWindowEdge.Left);

        Assert.Equal(ToolWindowEdge.Left, target);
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

    [Fact]
    public void ContentSizedExtent_AtASide_IsAShareOfTheWidth()
    {
        Assert.Equal(1000 * ToolWindowDocking.ContentSizedSideShare,
            ToolWindowDocking.ContentSizedExtent(460, 160, 1000, 0, 100, atSide: true), 6);
    }

    [Fact]
    public void ContentSizedExtent_AtASide_TakesNoMoreThanItAsks()
    {
        Assert.Equal(460d, ToolWindowDocking.ContentSizedExtent(460, 160, 3000, 0, 100, atSide: true));
    }

    [Fact]
    public void ContentSizedExtent_AtASide_NeverLessThanItsLeast()
    {
        // The share of 500 would be 175, but the tool fits in no less than 220
        Assert.Equal(220d, ToolWindowDocking.ContentSizedExtent(460, 220, 500, 0, 100, atSide: true));
    }

    [Fact]
    public void ContentSizedExtent_AtASide_LeavesTheContentItsLeastRoomBeforeItsOwnLeast()
    {
        // A tool of 50 at the other side and the content's 100 leave only 150 of 300
        Assert.Equal(150d, ToolWindowDocking.ContentSizedExtent(460, 220, 300, 50, 100, atSide: true));
    }

    [Fact]
    public void ContentSizedExtent_AtTheTopOrBottom_TakesWhatItAsksUpToWhatTheContentLeaves()
    {
        Assert.Equal(300d, ToolWindowDocking.ContentSizedExtent(300, 300, 800, 50, 100, atSide: false));
        Assert.Equal(650d, ToolWindowDocking.ContentSizedExtent(900, 900, 800, 50, 100, atSide: false));
    }

    [Fact]
    public void ContentSizedExtent_Free_TakesWhatItAsks()
    {
        Assert.Equal(460d, ToolWindowDocking.ContentSizedExtent(460, 160, double.PositiveInfinity, 0, 100, atSide: true));
    }
}
