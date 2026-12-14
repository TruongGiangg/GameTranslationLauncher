using GameTranslationLauncher.Application.Installation;
using GameTranslationLauncher.Domain.Installation;

namespace GameTranslationLauncher.Infrastructure.Ggpk;

/// <summary>
/// Đọc trạng thái file thường như cũ; với destination nằm trong ggpk thì hash file bên trong container.
/// </summary>
public sealed class GgpkAwareInstalledFileStateReader : IInstalledFileStateReader
{
    private readonly IInstalledFileStateReader fileSystemReader;
    private readonly GgpkPatcherTool tool;
    private readonly SemaphoreSlim gate = new(1, 1);
    private readonly Dictionary<string, (long SizeBytes, string Sha256)> hashes = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> loadedPrefixes = new(StringComparer.OrdinalIgnoreCase);
    private string? cacheKey;

    public GgpkAwareInstalledFileStateReader(IInstalledFileStateReader fileSystemReader, GgpkPatcherTool tool)
    {
        this.fileSystemReader = fileSystemReader;
        this.tool = tool;
    }

    public async Task<InstalledFileState> ReadAsync(
        string gameRoot,
        string relativePath,
        CancellationToken cancellationToken = default)
    {
        if (!GgpkContainerPath.IsContainerPath(relativePath))
        {
            return await fileSystemReader.ReadAsync(gameRoot, relativePath, cancellationToken);
        }

        var path = GgpkContainerPath.Parse(gameRoot, relativePath);
        var container = new FileInfo(path.ContainerFile);
        if (!container.Exists)
        {
            return InstalledFileState.Missing;
        }

        await gate.WaitAsync(cancellationToken);
        try
        {
            // NOTE(ggpk-cache): một lần hash mở index của file 150+ GB; cache theo kích thước và
            // thời điểm ghi của container nên mọi lần patch (kể cả do game cập nhật) đều làm mới cache.
            var key = $"{container.FullName}|{container.Length}|{container.LastWriteTimeUtc.Ticks}";
            if (key != cacheKey)
            {
                hashes.Clear();
                loadedPrefixes.Clear();
                cacheKey = key;
            }

            if (loadedPrefixes.Add(path.HashPrefix))
            {
                try
                {
                    var found = await tool.HashAsync(container.FullName, [path.HashPrefix], cancellationToken);
                    foreach (var (file, state) in found)
                    {
                        hashes[file] = state;
                    }
                }
                catch
                {
                    loadedPrefixes.Remove(path.HashPrefix);
                    throw;
                }
            }

            return hashes.TryGetValue(path.InnerPath, out var hit)
                ? new InstalledFileState(true, hit.SizeBytes, hit.Sha256)
                : InstalledFileState.Missing;
        }
        finally
        {
            gate.Release();
        }
    }
}
