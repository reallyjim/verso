using Verso.Application.Covers;

namespace Verso.Infrastructure.Covers;

/// <summary>
/// <see cref="ICoverStorage"/> on a directory (COVERS_PATH, a mounted volume in Docker Compose). Files are
/// named only by ID ("{id}.jpg"), so no user or provider text ever becomes part of a path.
/// </summary>
public sealed class FileSystemCoverStorage(string root) : ICoverStorage
{
    public async Task SaveAsync(Guid id, byte[] jpeg, CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(root);
        // Write to a temporary name first, so a half-written file is never served under the real name.
        var temporary = Path.Combine(root, $"{id:N}.tmp");
        await File.WriteAllBytesAsync(temporary, jpeg, cancellationToken);
        File.Move(temporary, PathOf(id));
    }

    public Task<Stream?> OpenReadAsync(Guid id, CancellationToken cancellationToken)
    {
        var path = PathOf(id);
        return Task.FromResult<Stream?>(File.Exists(path)
            ? new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 64 * 1024, useAsync: true)
            : null);
    }

    public Task DeleteAsync(Guid id, CancellationToken cancellationToken)
    {
        File.Delete(PathOf(id)); // no error when it does not exist
        return Task.CompletedTask;
    }

    private string PathOf(Guid id) => Path.Combine(root, $"{id:N}.jpg");
}
