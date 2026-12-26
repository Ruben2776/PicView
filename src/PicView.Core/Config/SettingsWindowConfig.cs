namespace PicView.Core.Config;

public sealed class SettingsWindowConfig()
    : RememberedWindowConfig<SettingsWindowConfig.SettingsWindowProperties>("SettingsWindow.json")
{
    public class SettingsWindowProperties : RememberedWindowProperties
    {
        public int LastTab { get; set; }

        /// <summary>
        /// How far the settings page was scrolled down when the window closed, so it reopens at the same spot.
        /// </summary>
        public double ScrollOffset { get; set; }
    }
}
