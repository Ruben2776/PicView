namespace PicView.Core.Titles;

public readonly record struct ImageTitleInfo(FileInfo FileInfo, uint Width, uint Height, int Index, int FileCount,
    string? ProofDescription = null);
