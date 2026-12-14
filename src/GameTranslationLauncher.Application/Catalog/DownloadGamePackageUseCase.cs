namespace GameTranslationLauncher.Application.Catalog;

public sealed class DownloadGamePackageUseCase(IRemotePackageRepository repository)
{
    public Task ExecuteAsync(AvailableGamePackage package, IProgress<int> progress, CancellationToken cancellationToken)
    {
        return package.Remote is null
            ? Task.CompletedTask
            : repository.DownloadAsync(package, progress, cancellationToken);
    }
}
