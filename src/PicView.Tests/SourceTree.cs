namespace PicView.Tests;

/// <summary>
/// Finds the source tree from the test output folder, for tests that read source files.
/// </summary>
internal static class SourceTree
{
    /// <summary>
    /// The folder that holds <c>PicView.slnx</c>.
    /// </summary>
    internal static string Src { get; } = FindSrc();

    private static readonly string[] SkippedSegments = ["bin", "obj", "PicView.Tests", "PicView.Benchmarks"];

    /// <summary>
    /// Every line of the production code that <paramref name="offends"/> picks out, as <c>path:line: text</c>.
    /// </summary>
    /// <param name="offends">Given the file's path, relative to <see cref="Src"/> with forward slashes, and the
    /// line.</param>
    internal static List<string> FindOffenders(Func<string, string, bool> offends)
    {
        var offenders = new List<string>();
        foreach (var file in Directory.EnumerateFiles(Src, "*.cs", SearchOption.AllDirectories))
        {
            var relative = Path.GetRelativePath(Src, file);
            var segments = relative.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            if (segments.Any(s => SkippedSegments.Contains(s, StringComparer.Ordinal)))
            {
                continue;
            }

            var path = string.Join('/', segments);
            var lines = File.ReadAllLines(file);
            for (var i = 0; i < lines.Length; i++)
            {
                if (offends(path, lines[i]))
                {
                    offenders.Add($"{relative}:{i + 1}: {lines[i].Trim()}");
                }
            }
        }

        return offenders;
    }

    private static string FindSrc()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
        {
            if (File.Exists(Path.Combine(dir.FullName, "PicView.slnx")))
            {
                return dir.FullName;
            }
        }

        throw new InvalidOperationException("PicView.slnx not found above " + AppContext.BaseDirectory);
    }
}
