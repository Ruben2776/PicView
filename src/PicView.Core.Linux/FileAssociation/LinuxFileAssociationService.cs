using PicView.Core.FileAssociations;

namespace PicView.Core.Linux.FileAssociation;

/// <summary>
///     Linux implementation of <see cref="IFileAssociationService" />, backed by freedesktop.org desktop
///     entries and mimeapps.list.
/// </summary>
public class LinuxFileAssociationService : IFileAssociationService
{
    public Task<bool> RegisterFileAssociation(string extension, string description) =>
        Task.Run(() => LinuxFileAssociation.Register(extension, description));

    public Task<bool> UnregisterFileAssociation(string extension) =>
        Task.Run(() => LinuxFileAssociation.Unregister(extension));

    public Task<bool> IsFileAssociated(string extension) =>
        Task.Run(() => LinuxFileAssociation.IsAssociated(extension));
}
