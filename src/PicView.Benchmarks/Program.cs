using BenchmarkDotNet.Running;
using PicView.Benchmarks.Images;

/*

dotnet run -c Release --project src/PicView.Benchmarks

 */

// BenchmarkRunner.Run<EvictingDictionaryBenchmark>();
// BenchmarkRunner.Run<ImageBenchmarks>();
//BenchmarkRunner.Run<PreloadingBenchmark>();
//BenchmarkRunner.Run<TranslationBenchmarks>();
//BenchmarkRunner.Run<GalleryLoadBenchmarks>();
//BenchmarkRunner.Run<GalleryLayoutBenchmarks>();
//BenchmarkRunner.Run<SvgLoadBenchmarks>();
//BenchmarkRunner.Run<LanguageBenchmark>();
//BenchmarkRunner.Run<FileSizeBenchmark>();
//BenchmarkRunner.Run<ConfigBenchmark>();
//BenchmarkRunner.Run<ImageCacheBenchmarks>();
//BenchmarkRunner.Run<AspectRatioBenchmark>();
//BenchmarkRunner.Run<ImageTitleBenchmark>();
//BenchmarkRunner.Run<StartUpListingBenchmark>();
//BenchmarkRunner.Run<SdMetadataBenchmark>();
//BenchmarkRunner.Run<FileSortBenchmarks>();
//BenchmarkRunner.Run<ArchiveListingBenchmarks>();
BenchmarkRunner.Run<TiffLoadBenchmarks>();