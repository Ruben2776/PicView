using System.Text;
using ImageMagick;
using PicView.Avalonia.ImageHandling;
using PicView.Core.Panorama;

namespace PicView.Tests.Panorama;

/// <summary>
/// Decoding must take a panorama from GPano XMP only for the camera formats, and from the 2:1 shape otherwise.
/// </summary>
public class PanoramaDecodeTests : IDisposable
{
    private const string Gpano = "<GPano:ProjectionType>equirectangular</GPano:ProjectionType>";

    private readonly string _directory = Path.Combine(Path.GetTempPath(), $"PicView.PanoramaDecodeTests.{Guid.NewGuid():N}");

    public PanoramaDecodeTests()
    {
        Directory.CreateDirectory(_directory);
    }

    public void Dispose()
    {
        Directory.Delete(_directory, recursive: true);
    }

    [AvaloniaFact]
    public async Task GetImageModelAsync_JpegWithGPano_SetsXmpPanorama()
    {
        var file = CreateImage("photo.jpg", 2000, 1000, MagickFormat.Jpeg, Gpano);

        using var model = await GetImageModel.GetImageModelAsync(file);

        Assert.Equal(PanoramaSource.XmpMetadata, model.Panorama!.Source);
    }

    [AvaloniaFact]
    public async Task GetImageModelAsync_PngTwoToOne_SetsAspectRatioPanorama()
    {
        var file = CreateImage("two-to-one.png", 2000, 1000, MagickFormat.Png, null);

        using var model = await GetImageModel.GetImageModelAsync(file);

        Assert.Equal(PanoramaSource.AspectRatio, model.Panorama!.Source);
    }

    [AvaloniaFact]
    public async Task GetImageModelAsync_PngWithGPano_IgnoresXmp()
    {
        var file = CreateImage("wide.png", 3000, 1000, MagickFormat.Png, Gpano);

        // Guard: the file really carries XMP, so a null panorama is the extension gate and not a missing packet
        using (var pinged = new MagickImage())
        {
            pinged.Ping(file);
            Assert.NotNull(pinged.GetXmpProfile());
        }

        using var model = await GetImageModel.GetImageModelAsync(file);

        Assert.Null(model.Panorama);
    }

    [AvaloniaFact]
    public async Task GetImageModelAsync_TallJpegTurnedUpright_SetsTheUprightPanorama()
    {
        // Stored on its side, 1000x2000; EXIF orientation 6 shows it upright as a 2:1 picture
        var file = CreateImage("turned.jpg", 1000, 2000, MagickFormat.Jpeg, null, Orientation.RightTop);

        using var model = await GetImageModel.GetImageModelAsync(file);

        // Guard: the bitmap is shown upright
        Assert.Equal(2000u, model.PixelWidth);
        Assert.Equal(PanoramaSource.AspectRatio, model.Panorama!.Source);
        Assert.Equal(2000u, model.Panorama.Width);
        Assert.Equal(1000u, model.Panorama.Height);
        Assert.Equal(2000u, model.Panorama.FullWidth);
        Assert.Equal(1000u, model.Panorama.FullHeight);
    }

    [AvaloniaFact]
    public async Task GetImageModelAsync_WideJpegTurnedUpright_IsNoPanorama()
    {
        // Stored 2:1, but EXIF orientation 6 shows it upright as a 1:2 picture, which is not a sphere
        var file = CreateImage("standing.jpg", 2000, 1000, MagickFormat.Jpeg, null, Orientation.RightTop);

        using var model = await GetImageModel.GetImageModelAsync(file);

        Assert.Equal(1000u, model.PixelWidth);
        Assert.Null(model.Panorama);
    }

    private FileInfo CreateImage(string name, uint width, uint height, MagickFormat format, string? xmpPacket,
        Orientation orientation = Orientation.Undefined)
    {
        using var image = new MagickImage(MagickColors.SkyBlue, width, height);
        var path = Path.Combine(_directory, name);
        if (orientation is not Orientation.Undefined)
        {
            var exif = new ExifProfile();
            exif.SetValue(ExifTag.Orientation, (ushort)orientation);
            image.SetProfile(exif);
            image.Orientation = orientation;
        }

        // Magick writes a PNG's XMP after the pixels, where a ping does not reach it, so a PNG gets its packet
        // as an iTXt chunk straight after the header, where a camera-style reader finds it
        if (xmpPacket is not null && format is not MagickFormat.Png)
        {
            image.SetProfile(new XmpProfile(Encoding.UTF8.GetBytes(xmpPacket)));
        }

        image.Write(path, format);
        if (xmpPacket is not null && format is MagickFormat.Png)
        {
            InsertXmpChunk(path, xmpPacket);
        }

        return new FileInfo(path);
    }

    private static void InsertXmpChunk(string path, string xmpPacket)
    {
        // Signature (8) + IHDR chunk (4 length + 4 type + 13 data + 4 crc)
        const int afterHeader = 33;

        var data = new List<byte>();
        data.AddRange("XML:com.adobe.xmp"u8.ToArray());
        data.AddRange(new byte[] { 0, 0, 0, 0, 0 });
        data.AddRange(Encoding.UTF8.GetBytes(xmpPacket));

        var chunk = new List<byte>();
        chunk.AddRange(BitConverter.GetBytes(System.Buffers.Binary.BinaryPrimitives.ReverseEndianness(data.Count)));
        var typeAndData = new List<byte>("iTXt"u8.ToArray());
        typeAndData.AddRange(data);
        chunk.AddRange(typeAndData);
        chunk.AddRange(BitConverter.GetBytes(System.Buffers.Binary.BinaryPrimitives.ReverseEndianness(Crc32(typeAndData))));

        var bytes = File.ReadAllBytes(path).ToList();
        bytes.InsertRange(afterHeader, chunk);
        File.WriteAllBytes(path, bytes.ToArray());
    }

    private static uint Crc32(List<byte> bytes)
    {
        var crc = 0xFFFFFFFFu;
        foreach (var value in bytes)
        {
            crc ^= value;
            for (var bit = 0; bit < 8; bit++)
            {
                crc = (crc & 1) is 1 ? (crc >> 1) ^ 0xEDB88320u : crc >> 1;
            }
        }

        return ~crc;
    }
}
