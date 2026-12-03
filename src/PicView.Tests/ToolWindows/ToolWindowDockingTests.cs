using PicView.Core.Sizing;
using PicView.Core.ToolWindows;
using Xunit;

namespace PicView.Tests.ToolWindows;

public class ToolWindowDockingTests
{
    [Fact]
    public void OpensAs_RememberedWindowed_StaysWindowed()
    {
        var mode = ToolWindowDocking.OpensAs(ToolWindowMode.Windowed, ToolWindowEdge.Right, new HashSet<ToolWindowEdge>());

        Assert.Equal(ToolWindowMode.Windowed, mode);
    }

    [Fact]
    public void OpensAs_RememberedFloating_StaysFloating()
    {
        var mode = ToolWindowDocking.OpensAs(ToolWindowMode.Floating, ToolWindowEdge.Right, new HashSet<ToolWindowEdge>());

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
    public void DockTargetAt_NearTheTopOrBottomAwayFromTheSides_IsNoTarget()
    {
        Assert.Null(ToolWindowDocking.DockTargetAt(500, 10, 1000, 800, 40, new HashSet<ToolWindowEdge>(), null));
        Assert.Null(ToolWindowDocking.DockTargetAt(500, 790, 1000, 800, 40, new HashSet<ToolWindowEdge>(), null));
    }

    [Fact]
    public void DockTargetAt_InsideRightBand_ReturnsRight()
    {
        var target = ToolWindowDocking.DockTargetAt(970, 300, 1000, 800, 40, new HashSet<ToolWindowEdge>(), null);

        Assert.Equal(ToolWindowEdge.Right, target);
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
    public void DockTargetAt_InACorner_IsTheSide()
    {
        // Nearer the top than the left
        var target = ToolWindowDocking.DockTargetAt(30, 10, 1000, 800, 40, new HashSet<ToolWindowEdge>(), null);

        Assert.Equal(ToolWindowEdge.Left, target);
    }

    [Theory]
    // A window narrower than two zones puts the point in both
    [InlineData(25, ToolWindowEdge.Left)]
    [InlineData(35, ToolWindowEdge.Right)]
    public void DockTargetAt_InBothZones_IsTheNearerSide(double x, ToolWindowEdge expected)
    {
        Assert.Equal(expected, ToolWindowDocking.DockTargetAt(x, 300, 60, 800, 40, new HashSet<ToolWindowEdge>(), null));
    }

    [Fact]
    public void DockTargetAt_InBothZonesWithTheNearerTaken_IsTheOtherSide()
    {
        var taken = new HashSet<ToolWindowEdge> { ToolWindowEdge.Left };

        Assert.Equal(ToolWindowEdge.Right, ToolWindowDocking.DockTargetAt(25, 300, 60, 800, 40, taken, null));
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
    public void ContentSizedExtent_IsAShareOfTheWidth()
    {
        Assert.Equal(1000 * ToolWindowDocking.ContentSizedSideShare,
            ToolWindowDocking.ContentSizedExtent(460, 160, 1000, 0, 100), 6);
    }

    [Fact]
    public void ContentSizedExtent_TakesNoMoreThanItAsks()
    {
        Assert.Equal(460d, ToolWindowDocking.ContentSizedExtent(460, 160, 3000, 0, 100));
    }

    [Fact]
    public void ContentSizedExtent_NeverLessThanItsLeast()
    {
        // The share of 500 would be 175, but the tool fits in no less than 220
        Assert.Equal(220d, ToolWindowDocking.ContentSizedExtent(460, 220, 500, 0, 100));
    }

    [Fact]
    public void ContentSizedExtent_LeavesTheContentItsLeastRoomBeforeItsOwnLeast()
    {
        // A tool of 50 at the other side and the content's 100 leave only 150 of 300
        Assert.Equal(150d, ToolWindowDocking.ContentSizedExtent(460, 220, 300, 50, 100));
    }

    [Fact]
    public void ContentSizedExtent_Free_TakesWhatItAsks()
    {
        Assert.Equal(460d, ToolWindowDocking.ContentSizedExtent(460, 160, double.PositiveInfinity, 0, 100));
    }

    [Theory]
    [InlineData(ToolWindowMode.Windowed, ToolWindowEdge.Left, ToolWindowState.Windowed)]
    [InlineData(ToolWindowMode.Floating, ToolWindowEdge.Right, ToolWindowState.Floating)]
    [InlineData(ToolWindowMode.Docked, ToolWindowEdge.Left, ToolWindowState.DockedLeft)]
    [InlineData(ToolWindowMode.Docked, ToolWindowEdge.Right, ToolWindowState.DockedRight)]
    public void StateOf_NamesTheSideOnlyWhenDocked(ToolWindowMode mode, ToolWindowEdge edge, ToolWindowState expected)
    {
        Assert.Equal(expected, ToolWindowDocking.StateOf(mode, edge));
    }

    [Theory]
    [InlineData(ToolWindowState.Windowed)]
    [InlineData(ToolWindowState.Floating)]
    [InlineData(ToolWindowState.DockedLeft)]
    [InlineData(ToolWindowState.DockedRight)]
    public void ModeOf_RoundTripsThroughStateOf(ToolWindowState state)
    {
        var (mode, edge) = ToolWindowDocking.ModeOf(state);

        Assert.Equal(state, ToolWindowDocking.StateOf(mode, edge ?? ToolWindowEdge.Right));
        Assert.Equal(mode is ToolWindowMode.Docked, edge is not null);
    }

    [Fact]
    public void ShrinkFirstExtent_NoWidthYet_StartsAtThePreferredWidth()
    {
        Assert.Equal(500d, ToolWindowDocking.ShrinkFirstExtent(0, double.NaN, 1200, 500, 300, 0, 100));
    }

    [Fact]
    public void ShrinkFirstExtent_WindowFollowsItsContent_IsThePreferredWidth()
    {
        Assert.Equal(500d, ToolWindowDocking.ShrinkFirstExtent(350, 900, double.PositiveInfinity, 500, 300, 0, 100));
    }

    [Theory]
    [InlineData(500, 1200, 1100, 400)]
    [InlineData(500, 1200, 800, 300)]
    [InlineData(300, 800, 900, 400)]
    [InlineData(400, 900, 1300, 500)]
    public void ShrinkFirstExtent_TakesTheChangeFirst_BetweenItsLeastAndPreferredWidth(double current,
        double previousWidth, double width, double expected)
    {
        Assert.Equal(expected, ToolWindowDocking.ShrinkFirstExtent(current, previousWidth, width, 500, 300, 0, 100));
    }

    [Fact]
    public void ShrinkFirstExtent_LeavesTheContentItsLeastRoom()
    {
        // 450 wide, with 100 at the other side and 100 kept for the content
        Assert.Equal(250d, ToolWindowDocking.ShrinkFirstExtent(300, 500, 450, 500, 300, 100, 100));
    }
    [Theory]
    // 1200 wide with an 800 wide image: the tool takes the 400 left over
    [InlineData(1200, 800, 400)]
    // More room than its preferred width, all of it
    [InlineData(2400, 800, 1600)]
    // Less left over than its minimum: it keeps its minimum, and the image gives up the rest
    [InlineData(1000, 800, 300)]
    public void UnusedSpaceExtent_TakesWhatTheImageLeaves_ButNotLessThanItsMinimum(double width, double used,
        double expected)
    {
        Assert.Equal(expected, ToolWindowDocking.UnusedSpaceExtent(width, used, 300, 0, 100));
    }

    [Fact]
    public void UnusedSpaceExtent_LeavesTheOtherSideAndTheContentsLeastRoom()
    {
        Assert.Equal(400d, ToolWindowDocking.UnusedSpaceExtent(1200, 500, 300, 300, 100));
        Assert.Equal(250d, ToolWindowDocking.UnusedSpaceExtent(450, 800, 300, 100, 100));
    }
    [Theory]
    [InlineData(900, 900)]
    // Capped at its most
    [InlineData(1600, SizeDefaults.DockedAutoFitMaximumWidth)]
    // Never below its minimum, so the image gives up the rest
    [InlineData(100, 400)]
    public void UnusedScreenExtent_TakesTheScreensUnusedSpace_BetweenItsMinimumAndItsMost(double unused,
        double expected)
    {
        Assert.Equal(expected, ToolWindowDocking.UnusedScreenExtent(unused, 400, SizeDefaults.DockedAutoFitMaximumWidth));
    }
}
