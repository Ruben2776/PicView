namespace PicView.Core.ImageTransformations;

/// <summary>The edges of a crop selection a resize handle moves: two for a corner, one for an edge.</summary>
[Flags]
public enum CropHandle
{
    None = 0,
    Left = 1,
    Top = 2,
    Right = 4,
    Bottom = 8
}
