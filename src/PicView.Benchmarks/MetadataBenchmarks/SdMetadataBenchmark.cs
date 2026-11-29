using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;
using BenchmarkDotNet.Attributes;
using PicView.Core.Metadata;

namespace PicView.Benchmarks.MetadataBenchmarks;

/// <summary>
/// Reading AI Metadata the way the image info window does: the A1111 text block on its own, a small PNG holding
/// it in a tEXt chunk, and a ComfyUI PNG with a prompt graph and a large compressed workflow.
/// </summary>
[MemoryDiagnoser]
public class SdMetadataBenchmark
{
    private const int WorkflowNodes = 400;

    private string _a1111Text = string.Empty;
    private FileInfo _a1111Png = null!;
    private FileInfo _comfyPng = null!;

    [GlobalSetup]
    public void Setup()
    {
        _a1111Text = BuildA1111Text();

        var directory = Path.Combine(Path.GetTempPath(), "PicViewSdMetadataBenchmark");
        Directory.CreateDirectory(directory);

        var a1111Path = Path.Combine(directory, "a1111.png");
        File.WriteAllBytes(a1111Path, BuildPng(TextChunk("parameters", _a1111Text)));
        _a1111Png = new FileInfo(a1111Path);

        var comfyPath = Path.Combine(directory, "comfy.png");
        File.WriteAllBytes(comfyPath, BuildPng(
            TextChunk("prompt", BuildComfyPrompt()),
            CompressedInternationalChunk("workflow", BuildComfyWorkflow())));
        _comfyPng = new FileInfo(comfyPath);
    }

    [GlobalCleanup]
    public void Cleanup()
    {
        _a1111Png.Directory?.Delete(true);
    }

    [Benchmark]
    public SdMetadata ParseA1111() => SdMetadataParser.ParseA1111(_a1111Text);

    [Benchmark]
    public SdMetadata? ReadA1111Png() => SdMetadataReader.Read(_a1111Png);

    [Benchmark]
    public SdMetadata? ReadComfyPng() => SdMetadataReader.Read(_comfyPng);

    private static string BuildA1111Text()
    {
        var sb = new StringBuilder();
        for (var i = 0; i < 12; i++)
        {
            sb.Append("a cat wearing a hat, (masterpiece:1.2), best quality, <lora:detail:0.8>, line ").Append(i)
                .Append("\r\n");
        }

        sb.Append("Negative prompt: blurry, worst quality, low resolution, extra limbs: none, watermark\r\n");
        sb.Append("more things to avoid, jpeg artifacts\r\n");
        sb.Append("Steps: 25, Sampler: DPM++ 2M Karras, CFG scale: 7, Seed: 1234567890, Size: 512x768, ");
        sb.Append("Model hash: 0123456789, Model: someModel, Denoising strength: 0.4, Version: v1.9.4");
        return sb.ToString();
    }

    private static string BuildComfyPrompt() =>
        """
        {
          "3": { "class_type": "KSampler", "inputs": { "seed": 1234567890, "steps": 25, "cfg": 7.0,
                 "sampler_name": "dpmpp_2m", "scheduler": "karras", "denoise": 1.0,
                 "model": ["4", 0], "positive": ["6", 0], "negative": ["7", 0] } },
          "4": { "class_type": "CheckpointLoaderSimple", "inputs": { "ckpt_name": "someModel.safetensors" } },
          "6": { "class_type": "CLIPTextEncode", "inputs": { "text": "a cat wearing a hat, masterpiece", "clip": ["4", 1] } },
          "7": { "class_type": "CLIPTextEncode", "inputs": { "text": "blurry, worst quality", "clip": ["4", 1] } }
        }
        """;

    /// <summary>An editor graph of a few hundred KB, the size ComfyUI writes for a real workflow.</summary>
    private static string BuildComfyWorkflow()
    {
        var sb = new StringBuilder();
        sb.Append("{\"last_node_id\":").Append(WorkflowNodes).Append(",\"nodes\":[");
        for (var i = 0; i < WorkflowNodes; i++)
        {
            if (i > 0)
            {
                sb.Append(',');
            }

            sb.Append("{\"id\":").Append(i)
                .Append(",\"type\":\"CLIPTextEncode\",\"pos\":[").Append(i * 37).Append(',').Append(i * 11)
                .Append("],\"size\":{\"0\":400,\"1\":200},\"flags\":{},\"order\":").Append(i)
                .Append(",\"mode\":0,\"inputs\":[{\"name\":\"clip\",\"type\":\"CLIP\",\"link\":").Append(i)
                .Append("}],\"outputs\":[{\"name\":\"CONDITIONING\",\"type\":\"CONDITIONING\",\"links\":[").Append(i + 1)
                .Append("],\"slot_index\":0}],\"properties\":{\"Node name for S&R\":\"CLIPTextEncode\"},")
                .Append("\"widgets_values\":[\"a cat wearing a hat, masterpiece, best quality, node ").Append(i)
                .Append("\"]}");
        }

        sb.Append("],\"links\":[],\"groups\":[],\"config\":{},\"extra\":{},\"version\":0.4}");
        return sb.ToString();
    }

    private static byte[] BuildPng(params ReadOnlySpan<byte[]> chunks)
    {
        using var png = new MemoryStream();
        png.Write([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]);
        foreach (var chunk in chunks)
        {
            png.Write(chunk);
        }

        png.Write(Chunk("IEND", []));
        return png.ToArray();
    }

    private static byte[] TextChunk(string keyword, string text)
    {
        using var data = new MemoryStream();
        data.Write(Encoding.Latin1.GetBytes(keyword));
        data.WriteByte(0);
        data.Write(Encoding.Latin1.GetBytes(text));
        return Chunk("tEXt", data.ToArray());
    }

    private static byte[] CompressedInternationalChunk(string keyword, string text)
    {
        using var data = new MemoryStream();
        data.Write(Encoding.Latin1.GetBytes(keyword));
        data.WriteByte(0);
        // Compression flag, compression method, empty language tag, empty translated keyword
        data.Write([1, 0, 0, 0]);
        using (var zlib = new ZLibStream(data, CompressionLevel.Optimal, leaveOpen: true))
        {
            zlib.Write(Encoding.UTF8.GetBytes(text));
        }

        return Chunk("iTXt", data.ToArray());
    }

    /// <summary>Length, type, data and a CRC the reader does not check.</summary>
    private static byte[] Chunk(string type, byte[] data)
    {
        var chunk = new byte[12 + data.Length];
        BinaryPrimitives.WriteUInt32BigEndian(chunk, (uint)data.Length);
        Encoding.ASCII.GetBytes(type, chunk.AsSpan(4));
        data.CopyTo(chunk, 8);
        return chunk;
    }

    /*

    BenchmarkDotNet v0.16.0-preview.1, Windows 11 (10.0.26300.9974)
    AMD Ryzen 7 9800X3D 4.70GHz, 1 CPU, 8 logical and 8 physical cores
    .NET SDK 11.0.100
      [Host]     : .NET 11.0.0 (11.0.0, 11.0.26.53018), X64 RyuJIT x86-64-v4
      DefaultJob : .NET 11.0.0 (11.0.0, 11.0.26.53018), X64 RyuJIT x86-64-v4

    Before: one array per text chunk, the inflated and indented text copied before decoding, the A1111 text
    split into lines and joined back, and the file opened twice.

    | Method       | Mean         | Error       | StdDev       | Gen0     | Gen1     | Gen2     | Allocated  |
    |------------- |-------------:|------------:|-------------:|---------:|---------:|---------:|-----------:|
    | ParseA1111   |     555.0 ns |    11.05 ns |     13.16 ns |   0.1669 |   0.0010 |        - |    8.18 KB |
    | ReadA1111Png | 215,002.5 ns | 6,775.92 ns | 19,550.08 ns |        - |        - |        - |    20.8 KB |
    | ReadComfyPng | 893,365.3 ns | 5,435.25 ns |  4,538.68 ns | 671.8750 | 666.0156 | 666.0156 | 3038.41 KB |

    After: pooled chunk and inflate buffers, text decoded from the stream's own buffer, the A1111 parts taken
    as spans of the text, parsed JSON indented without parsing it again, and one file open.

    | Method       | Mean         | Error       | StdDev      | Gen0     | Gen1     | Gen2     | Allocated  |
    |------------- |-------------:|------------:|------------:|---------:|---------:|---------:|-----------:|
    | ParseA1111   |     435.5 ns |     8.23 ns |     8.80 ns |   0.1025 |   0.0010 |        - |    5.03 KB |
    | ReadA1111Png | 107,006.1 ns | 3,270.96 ns | 9,489.64 ns |   0.2441 |        - |        - |   12.05 KB |
    | ReadComfyPng | 778,320.4 ns | 6,842.10 ns | 6,065.34 ns | 652.3438 | 650.3906 | 650.3906 | 2632.73 KB |

     */
}
