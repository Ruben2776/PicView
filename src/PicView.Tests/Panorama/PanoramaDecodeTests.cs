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

    private FileInfo CreateImage(string name, uint width, uint height, MagickFormat format, string? xmpPacket)
    {
        using var image = new MagickImage(MagickColors.SkyBlue, width, height);
        var path = Path.Combine(_directory, name);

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
