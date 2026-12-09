using PicView.Avalonia.DragAndDrop;
using PicView.Avalonia.Views.UC;
using PicView.Core.Config;

namespace PicView.Tests.Controls;

[Collection("Sequential")]
public class BottomBarTests
{
    public BottomBarTests()
    {
        SetDefaults();
    }

    [AvaloniaFact]
    public void ButtonsPanel_NoSavedLayout_IsTheDefaultLayout()
    {
        var bar = new BottomBar();

        Assert.Equal(ToolbarButtonIds.Default, Ids(bar));
    }

    [AvaloniaFact]
    public void ButtonsPanel_SavedLayout_IsInItsOrderAndSkipsUnknownIds()
    {
        Settings.UIProperties.ToolbarButtons =
            [ToolbarButtonIds.Next, "RemovedButton", ToolbarButtonIds.Print, ToolbarButtonIds.Open];
        try
        {
            var bar = new BottomBar();

            Assert.Equal([ToolbarButtonIds.Next, ToolbarButtonIds.Print, ToolbarButtonIds.Open], Ids(bar));
        }
        finally
        {
            Settings.UIProperties.ToolbarButtons = null;
        }
    }

    [AvaloniaFact]
    public void CreateButton_EveryId_IsTheButtonSavedByThatId()
    {
        var ids = typeof(ToolbarButtonIds).GetFields()
            .Where(field => field.IsLiteral)
            .Select(field => (string)field.GetRawConstantValue()!);

        Assert.All(ids, id => Assert.Equal(id, ToolbarButtonDragDrop.GetId(ToolbarButtonDragDrop.CreateButton(id))));
    }

    private static string?[] Ids(BottomBar bar) =>
        bar.ButtonsPanel.Children.Select(ToolbarButtonDragDrop.GetId).ToArray();
}
