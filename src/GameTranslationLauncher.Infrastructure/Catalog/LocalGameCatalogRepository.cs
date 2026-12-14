using System.Security.Cryptography;
using GameTranslationLauncher.Application.Catalog;

namespace GameTranslationLauncher.Infrastructure.Catalog;

/// <summary>
/// Quét đúng cấu trúc games/&lt;slug&gt;/dist/launcher/launcher-package.json của catalog local.
/// </summary>
public sealed class LocalGameCatalogRepository : IGameCatalogRepository
{
    private readonly IReadOnlyList<string> gamesRoots;
    private readonly IGamePackageRepository packageRepository;

    public LocalGameCatalogRepository(string gamesRoot, IGamePackageRepository packageRepository)
        : this(new[] { gamesRoot }, packageRepository)
    {
    }

    private readonly string? cacheRoot;

    public LocalGameCatalogRepository(IEnumerable<string> gamesRoots, IGamePackageRepository packageRepository,
        string? cacheRoot = null)
    {
        this.gamesRoots = gamesRoots.Select(root =>
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(root);
            return Path.GetFullPath(root);
        }).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        this.cacheRoot = cacheRoot;
        this.packageRepository = packageRepository;
    }

    public async Task<GameCatalogSnapshot> LoadAsync(CancellationToken cancellationToken = default)
    {
        var packages = new List<AvailableGamePackage>();
        var errors = new List<GameCatalogError>();
        var cacheOptions = new EnumerationOptions { IgnoreInaccessible = true, AttributesToSkip = FileAttributes.ReparsePoint };

        foreach (var gamesRoot in gamesRoots)
        {
            if (!Directory.Exists(gamesRoot))
            {
                continue;
            }

            var rootGameIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var gameDirectory in Directory.EnumerateDirectories(gamesRoot).Order())
            {
                cancellationToken.ThrowIfCancellationRequested();
                var manifestPath = Path.Combine(
                    gameDirectory,
                    "dist",
                    "launcher",
                    "launcher-package.json");
                if (!File.Exists(manifestPath))
                {
                    continue;
                }

                await TryAddPackageAsync(manifestPath, packages, errors, rootGameIds, cancellationToken);
            }
        }

        if (cacheRoot is not null && Directory.Exists(cacheRoot))
        {
            foreach (var game in Directory.EnumerateDirectories(cacheRoot, "*", cacheOptions))
            {
                foreach (var version in Directory.EnumerateDirectories(game, "*", cacheOptions))
                {
                    var path = Path.Combine(version, "launcher-package.json");
                    if (File.Exists(path))
                    {
                        await TryAddPackageAsync(path, packages, errors, null, cancellationToken);
                    }
                }
            }
        }

        return new GameCatalogSnapshot(
            packages
                .OrderBy(item => item.Package.DisplayName, StringComparer.CurrentCultureIgnoreCase)
                .ThenBy(item => item.Package.GameId, StringComparer.OrdinalIgnoreCase)
                .ToArray(),
            errors.ToArray());
    }

    private async Task TryAddPackageAsync(
        string manifestPath,
        List<AvailableGamePackage> packages,
        List<GameCatalogError> errors,
        HashSet<string>? rootGameIds,
        CancellationToken cancellationToken)
    {
        try
        {
            var package = await packageRepository.LoadAsync(manifestPath, cancellationToken);
            if (rootGameIds is null && !string.Equals(manifestPath,
                    Path.Combine(cacheRoot!, package.GameId, package.PackageVersion, "launcher-package.json"),
                    StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            if (rootGameIds is not null && !rootGameIds.Add(package.GameId))
            {
                errors.Add(new GameCatalogError(
                    manifestPath,
                    $"Game ID bị trùng trong catalog: '{package.GameId}'"));
                return;
            }

            var existing = packages.FindIndex(item => item.Package.GameId == package.GameId);
            if (existing >= 0 && Version.Parse(packages[existing].Package.PackageVersion) >= Version.Parse(package.PackageVersion))
            {
                return;
            }

            var manifestSha256 = await ComputeSha256Async(manifestPath, cancellationToken);
            if (existing >= 0)
            {
                packages.RemoveAt(existing);
            }
            packages.Add(new AvailableGamePackage(package, manifestPath, manifestSha256));
        }
        catch (GamePackageContractException exception)
        {
            errors.Add(new GameCatalogError(manifestPath, exception.Message));
        }
        catch (IOException exception)
        {
            errors.Add(new GameCatalogError(manifestPath, exception.Message));
        }
        catch (UnauthorizedAccessException exception)
        {
            errors.Add(new GameCatalogError(manifestPath, exception.Message));
        }
    }

    private static async Task<string> ComputeSha256Async(
        string filePath,
        CancellationToken cancellationToken)
    {
        await using var stream = new FileStream(
            filePath,
            FileMode.Open,
            FileAccess.Read,
            FileShare.Read,
            bufferSize: 4096,
            FileOptions.Asynchronous | FileOptions.SequentialScan);
        var hash = await SHA256.HashDataAsync(stream, cancellationToken);
        return Convert.ToHexStringLower(hash);
    }
}
