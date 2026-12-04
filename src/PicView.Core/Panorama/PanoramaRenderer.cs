using System.Numerics;

namespace PicView.Core.Panorama;

/// <summary>
/// Draws the view of a spherical panorama: for every pixel of the view it works out which direction of
/// the sphere that pixel looks at, and copies the colour found there, interpolating between pixels.
/// <para>
/// The work is plain arithmetic on byte buffers, so it runs anywhere, is deterministic, and can be
/// tested without a window. Rows are drawn in parallel; each row writes only its own pixels.
/// </para>
/// </summary>
public static class PanoramaRenderer
{
    private const float InvTwoPi = (float)(1 / (2 * Math.PI));
    private const float InvPi = (float)(1 / Math.PI);

    /// <summary>
    /// Draws <paramref name="camera"/>'s view of the panorama in <paramref name="source"/> into
    /// <paramref name="destination"/> as 32 bit BGRA pixels, <paramref name="width"/> by <paramref name="height"/>.
    /// </summary>
    /// <param name="source">The panorama as 32 bit BGRA pixels, row by row.</param>
    /// <param name="mapping">Where the image sits in the sphere.</param>
    /// <param name="camera">Where the view looks and how wide it is.</param>
    /// <param name="destination">The buffer that receives the view. It is overwritten completely.</param>
    /// <param name="width">The width of the view in pixels.</param>
    /// <param name="height">The height of the view in pixels.</param>
    /// <returns><c>false</c> when the buffers do not fit the sizes they are given.</returns>
    public static bool Render(byte[] source, PanoramaMapping mapping, PanoramaCamera camera,
        byte[] destination, int width, int height)
    {
        if (width <= 0 || height <= 0 ||
            mapping.ImageWidth <= 0 || mapping.ImageHeight <= 0 ||
            mapping.FullWidth <= 0 || mapping.FullHeight <= 0 ||
            source.Length < mapping.ImageWidth * mapping.ImageHeight * 4 ||
            destination.Length < width * height * 4)
        {
            return false;
        }

        var (forward, right, up) = PanoramaGeometry.Basis(camera);
        var focal = (float)PanoramaGeometry.FocalLength(height, camera.VerticalFieldOfView);
        var halfWidth = width / 2f;
        var halfHeight = height / 2f;
        var wrapX = mapping.WrapsHorizontally;

        Parallel.For(0, height, y =>
        {
            var sy = (halfHeight - y) / focal;
            var rowDirection = forward + (up * sy);
            var rowOffset = y * width * 4;

            for (var x = 0; x < width; x++)
            {
                var sx = (x - halfWidth) / focal;
                var direction = rowDirection + (right * sx);
                var length = direction.Length();
                if (length <= float.Epsilon)
                {
                    continue;
                }

                var latitude = MathF.Asin(Math.Clamp(direction.Y / length, -1f, 1f));
                var longitude = MathF.Atan2(direction.X, direction.Z);

                // The pixel of the full sphere the direction falls on, then where that lies in the cropped image
                var sphereX = (longitude * InvTwoPi + 0.5f) * mapping.FullWidth;
                var sphereY = (0.5f - latitude * InvPi) * mapping.FullHeight;
                var px = sphereX - mapping.CropLeft;
                var py = sphereY - mapping.CropTop;

                var pixel = Sample(source, mapping, px, py, wrapX);
                var offset = rowOffset + (x * 4);
                destination[offset] = (byte)(pixel & 0xFF);
                destination[offset + 1] = (byte)((pixel >> 8) & 0xFF);
                destination[offset + 2] = (byte)((pixel >> 16) & 0xFF);
                destination[offset + 3] = 0xFF;
            }
        });

        return true;
    }

    /// <summary>
    /// The BGRA colour at a fractional position of the image, interpolated between its four neighbours.
    /// Positions left of or right of the image wrap around when the image covers the whole sphere, and
    /// read the edge pixel otherwise; above and below the image is black.
    /// </summary>
    private static uint Sample(byte[] source, in PanoramaMapping mapping, float x, float y, bool wrapX)
    {
        var width = mapping.ImageWidth;
        var height = mapping.ImageHeight;

        if (float.IsNaN(x) || float.IsNaN(y) || y < 0 || y > height - 1)
        {
            return 0xFF000000;
        }

        var x0 = (int)MathF.Floor(x);
        var y0 = (int)MathF.Floor(y);
        var fx = x - x0;
        var fy = y - y0;

        // Across, the image either joins up at its edges or stops there
        var left = wrapX ? Mod(x0, width) : Math.Clamp(x0, 0, width - 1);
        var right = wrapX ? Mod(x0 + 1, width) : Math.Clamp(x0 + 1, 0, width - 1);

        var top = Math.Clamp(y0, 0, height - 1);
        var bottom = Math.Clamp(y0 + 1, 0, height - 1);

        var topLeft = ((top * width) + left) * 4;
        var topRight = ((top * width) + right) * 4;
        var bottomLeft = ((bottom * width) + left) * 4;
        var bottomRight = ((bottom * width) + right) * 4;

        var w00 = (1 - fx) * (1 - fy);
        var w10 = fx * (1 - fy);
        var w01 = (1 - fx) * fy;
        var w11 = fx * fy;

        var b = (source[topLeft] * w00) + (source[topRight] * w10) + (source[bottomLeft] * w01) + (source[bottomRight] * w11);
        var g = (source[topLeft + 1] * w00) + (source[topRight + 1] * w10) + (source[bottomLeft + 1] * w01) + (source[bottomRight + 1] * w11);
        var r = (source[topLeft + 2] * w00) + (source[topRight + 2] * w10) + (source[bottomLeft + 2] * w01) + (source[bottomRight + 2] * w11);

        return 0xFF000000u | ((uint)r << 16) | ((uint)g << 8) | (uint)b;
    }

    private static int Mod(int value, int modulus)
    {
        var result = value % modulus;
        return result < 0 ? result + modulus : result;
    }
}