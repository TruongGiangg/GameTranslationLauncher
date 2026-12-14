using GameTranslationLauncher.Application.Settings;
using GameTranslationLauncher.Domain.Settings;

namespace GameTranslationLauncher.Application.Catalog;

/// <summary>
/// Tải catalog và ghép mỗi package với installation được dùng gần nhất.
/// Không kiểm tra thư mục game, receipt hoặc hash trong luồng khởi động.
/// </summary>
public sealed class LoadGameCatalogUseCase
{
    private readonly IGameCatalogRepository catalogRepository;
    private readonly ILauncherSettingsRepository settingsRepository;
    private readonly IRemotePackageRepository? remote;

    public LoadGameCatalogUseCase(
        IGameCatalogRepository catalogRepository,
        ILauncherSettingsRepository settingsRepository,
        IRemotePackageRepository? remote = null)
    {
        this.remote = remote;
        this.catalogRepository = catalogRepository;
        this.settingsRepository = settingsRepository;
    }

    public async Task<GameCatalogResult> ExecuteAsync(CancellationToken cancellationToken = default)
    {
        var catalogTask = catalogRepository.LoadAsync(cancellationToken);
        var settingsTask = settingsRepository.LoadAsync(cancellationToken);
        await Task.WhenAll(catalogTask, settingsTask);

        var catalog = await catalogTask;
        var settings = await settingsTask;
        var items = new List<GameCatalogItem>(catalog.Packages.Count);

        foreach (var availablePackage in catalog.Packages)
        {
            var installation = FindMostRecentInstallation(
                settings,
                availablePackage.Package.GameId);
            items.Add(new GameCatalogItem(
                availablePackage,
                installation?.InstallationId,
                installation?.GameRoot,
                Domain.Installation.InstallationStatus.Unknown));
        }

        return new GameCatalogResult(items, catalog.Errors);
    }

    public async Task<GameCatalogResult?> CheckForUpdatesAsync(
        GameCatalogResult local, CancellationToken cancellationToken = default)
    {
        if (remote is null)
        {
            return null;
        }

        try
        {
            var entries = await remote.LoadCatalogAsync(cancellationToken);
            var items = local.Items.ToDictionary(item => item.AvailablePackage.Package.GameId, StringComparer.OrdinalIgnoreCase);
            var settings = await settingsRepository.LoadAsync(cancellationToken);
            var changed = false;
            foreach (var entry in entries)
            {
                if (items.TryGetValue(entry.GameId, out var current)
                    && Version.Parse(current.AvailablePackage.Package.PackageVersion) >= Version.Parse(entry.PackageVersion))
                {
                    continue;
                }

                AvailableGamePackage package;
                try
                {
                    package = await remote.LoadManifestAsync(entry, cancellationToken);
                }
                catch (Exception) when (!cancellationToken.IsCancellationRequested)
                {
                    // One missing or invalid release asset should not hide other games.
                    continue;
                }
                var installation = FindMostRecentInstallation(settings, entry.GameId);
                items[entry.GameId] = new GameCatalogItem(package, installation?.InstallationId,
                    installation?.GameRoot, Domain.Installation.InstallationStatus.NotInstalled);
                changed = true;
            }

            return changed ? new GameCatalogResult(items.Values.ToArray(), local.Errors) : null;
        }
        catch (Exception) when (!cancellationToken.IsCancellationRequested)
        {
            // A timeout or invalid feed must leave the local library usable offline.
            return null;
        }
    }

    private static GameInstallationSetting? FindMostRecentInstallation(
        LauncherSettings settings,
        string gameId)
    {
        return settings.Installations
            .Where(item => string.Equals(item.GameId, gameId, StringComparison.OrdinalIgnoreCase))
            .MaxBy(item => item.LastUsedAtUtc);
    }
}
