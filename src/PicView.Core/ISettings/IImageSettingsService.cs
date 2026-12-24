namespace PicView.Core.ISettings;

public interface IImageSettingsService
{
    /// <summary>Redraws every viewer with the scaling the settings record holds.</summary>
    void ApplyScaling();
}
