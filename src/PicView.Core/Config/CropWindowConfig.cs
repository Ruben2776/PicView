namespace PicView.Core.Config;

public sealed class CropWindowConfig() : RememberedWindowConfig<CropWindowConfig.CropWindowProperties>("CropWindow.json")
{
    public class CropWindowProperties : RememberedToolWindowProperties;
}
