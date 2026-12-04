using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;
using Avalonia.VisualTree;
using PicView.Avalonia.CustomControls;

namespace PicView.Tests.Controls;

internal static class PopUpTestHelper
{
    /// <summary>
    /// Waits for a shown pop-up's opening slide to end, so clicks land where its controls are drawn. The slide runs on
    /// real time, which only moves on as the render timer ticks.
    /// </summary>
    public static void WaitForOpening(AnimatedPopUp popUp)
    {
        var border = popUp.GetVisualDescendants().OfType<Border>().First(b => b.Name == "PART_Border");
        var deadline = DateTime.UtcNow.AddSeconds(3);
        while (border.Opacity < 1 && DateTime.UtcNow < deadline)
        {
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
            Dispatcher.UIThread.RunJobs();
            Thread.Sleep(10);
        }
    }
}
