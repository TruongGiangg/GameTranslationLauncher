using GameTranslationLauncher.Application.Installation;
using GameTranslationLauncher.Infrastructure.FileSystem;

namespace GameTranslationLauncher.Infrastructure.Ggpk;

/// <summary>
/// Một lần ghi vào một Content.ggpk: gom file đã xác minh hash vào thư mục tạm rồi chạy tool một lần,
/// sau đó hash lại bên trong container để xác nhận.
/// </summary>
internal sealed class GgpkPatchBatch : IDisposable
{
    private readonly GgpkPatcherTool tool;
    private readonly string stagingDirectory;
    private readonly Dictionary<string, (long SizeBytes, string Sha256)> expected = new(StringComparer.OrdinalIgnoreCase);

    public GgpkPatchBatch(GgpkPatcherTool tool, string containerFile, string workDirectory)
    {
        this.tool = tool;
        ContainerFile = containerFile;
        stagingDirectory = workDirectory;
    }

    public string ContainerFile { get; }

    public int Count => expected.Count;

    public async Task AddAsync(
        string sourcePath,
        string innerPath,
        string sha256,
        long sizeBytes,
        CancellationToken cancellationToken)
    {
        var target = Path.Combine(stagingDirectory, innerPath.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        File.Copy(sourcePath, target, overwrite: true);
        var hash = await Sha256File.ComputeAsync(target, cancellationToken);
        if (new FileInfo(target).Length != sizeBytes
            || !string.Equals(hash, sha256, StringComparison.OrdinalIgnoreCase))
        {
            throw new InstallationOperationException(
                InstallationErrorCode.PackageCorrupted,
                $"File '{innerPath}' không khớp hash trước khi ghi vào ggpk.");
        }

        expected[innerPath] = (sizeBytes, sha256);
    }

    /// <param name="onProgress">Nhận số file đã ghi; gọi thêm một lần với <see cref="Count"/> trước bước xác minh.</param>
    public async Task PatchAndVerifyAsync(Action<int>? onProgress = null)
    {
        if (expected.Count == 0)
        {
            return;
        }

        var patched = 0;
        await tool.PatchAsync(ContainerFile, stagingDirectory, () => onProgress?.Invoke(++patched));
        var prefixes = expected.Keys
            .Select(inner => new GgpkContainerPath(ContainerFile, inner).HashPrefix)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
        var actual = await tool.HashAsync(ContainerFile, prefixes, CancellationToken.None);
        foreach (var (inner, file) in expected)
        {
            if (!actual.TryGetValue(inner, out var state)
                || state.SizeBytes != file.SizeBytes
                || !string.Equals(state.Sha256, file.Sha256, StringComparison.OrdinalIgnoreCase))
            {
                throw new IOException($"'{inner}' trong ggpk không khớp hash sau khi ghi.");
            }
        }
    }

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(stagingDirectory))
            {
                Directory.Delete(stagingDirectory, recursive: true);
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // Thư mục tạm riêng của operation; sót lại không ảnh hưởng game hay receipt.
        }
    }
}
