namespace GameTranslationLauncher.Application.Catalog;

public interface IRemotePackageRepository
{
    Task<IReadOnlyList<RemotePackageEntry>> LoadCatalogAsync(CancellationToken cancellationToken);
    Task<AvailableGamePackage> LoadManifestAsync(RemotePackageEntry entry, CancellationToken cancellationToken);
    Task DownloadAsync(AvailableGamePackage package, IProgress<int> progress, CancellationToken cancellationToken);
}
