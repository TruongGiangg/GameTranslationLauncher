using GameTranslationLauncher.Application.Installation;
using GameTranslationLauncher.Domain.Packages;

namespace GameTranslationLauncher.Infrastructure.FileSystem;

/// <summary>
/// Xác minh marker file/directory của game bằng file system local.
/// </summary>
public sealed class FileSystemGameInstallationDetector : IGameInstallationDetector
{
    public Task<bool> IsMatchAsync(
        string gameRoot,
        GameInstallDetection detection,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!Directory.Exists(gameRoot))
        {
            return Task.FromResult(false);
        }

        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(detection.MarkerSets.Any(set => set.All(marker => Exists(gameRoot, marker))));
    }

    private static bool Exists(string gameRoot, GameDetectionMarker marker)
    {
        var path = SafeGamePathResolver.Resolve(gameRoot, marker.Path);
        return marker.Kind switch
        {
            GameDetectionMarkerKind.File => File.Exists(path),
            GameDetectionMarkerKind.Directory => Directory.Exists(path),
            _ => false
        };
    }
}
