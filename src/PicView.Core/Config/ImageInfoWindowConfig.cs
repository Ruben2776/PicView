namespace PicView.Core.Config;

public sealed class ImageInfoWindowConfig()
    : RememberedWindowConfig<ImageInfoWindowConfig.ImageInfoWindowProperties>("ImageInfoWindow.json")
{
    public class ImageInfoWindowProperties : RememberedToolWindowProperties
    {
        public ImageInfoWindowProperties()
        {
            Width = 850;
            Height = 495;
        }
    }
}
