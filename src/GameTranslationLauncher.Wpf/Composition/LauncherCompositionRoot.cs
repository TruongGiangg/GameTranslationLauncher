using System.IO;
using System.Reflection;
using GameTranslationLauncher.Application.Catalog;
using GameTranslationLauncher.Application.Installation;
using GameTranslationLauncher.Application.Settings;
using GameTranslationLauncher.Application.Updates;
using GameTranslationLauncher.Infrastructure.Catalog;
using GameTranslationLauncher.Infrastructure.FileSystem;
using GameTranslationLauncher.Infrastructure.Logging;
using GameTranslationLauncher.Infrastructure.Persistence;
using GameTranslationLauncher.Infrastructure.Updates;
using GameTranslationLauncher.Wpf.ViewModels;
using GameTranslationLauncher.Wpf.Services;

namespace GameTranslationLauncher.Wpf.Composition;

/// <summary>
/// Ghép các implementation Infrastructure vào use case và ViewModel của WPF.
/// </summary>
public static class LauncherCompositionRoot
{
    private const string UpdateFeedOwner = "TruongGiangg";
    private const string UpdateFeedRepository = "GameTranslationLauncher";

    public static GameLibraryViewModel CreateGameLibraryViewModel(GameArtworkResolver? artworkResolver = null)
    {
        var storagePaths = LauncherStoragePaths.CreateDefault();
        var settingsRepository = new JsonLauncherSettingsRepository(storagePaths);
        var receiptRepository = new JsonInstallationReceiptRepository(storagePaths);
        var installationDetector = new FileSystemGameInstallationDetector();
        var installedFileStateReader = new Sha256InstalledFileStateReader();
        var packageIntegrityVerifier = new Sha256PackageIntegrityVerifier();
        var operationLogger = new JsonLinesInstallationOperationLogger(storagePaths);
        var buildInstallPlan = new BuildInstallPlanUseCase(
            installationDetector,
            receiptRepository,
            installedFileStateReader,
            packageIntegrityVerifier);
        var operationLock = new InstallationOperationLock();
        var installPreflight = new FileSystemInstallPlanPreflight(
            packageIntegrityVerifier,
            storagePaths);
        var installExecutor = new FileSystemInstallPlanExecutor(
            installPreflight,
            receiptRepository,
            storagePaths,
            operationLogger);
        var uninstallPreflight = new FileSystemUninstallPlanPreflight(storagePaths);
        var uninstallExecutor = new FileSystemUninstallPlanExecutor(
            uninstallPreflight,
            receiptRepository,
            storagePaths,
            operationLogger);
        var detectStatus = new DetectInstallationStatusUseCase(
            installationDetector,
            receiptRepository,
            installedFileStateReader);
        var catalogRepository = new LocalGameCatalogRepository(
            FindGamesRoots(),
            new JsonGamePackageRepository());
        var loadCatalogUseCase = new LoadGameCatalogUseCase(
            catalogRepository,
            settingsRepository);
        var checkGameStatusUseCase = new CheckGameStatusUseCase(detectStatus);
        var settings = new LauncherSettingsViewModel(
            new LoadLauncherPreferencesUseCase(settingsRepository),
            new SaveLauncherPreferencesUseCase(settingsRepository),
            new SaveLastSelectedGameUseCase(settingsRepository),
            new LauncherThemeManager(),
            new WindowsExternalUriLauncher());
        var updateViewModel = new UpdateViewModel(
            new CheckForLauncherUpdateUseCase(new GitHubReleaseFeedRepository(UpdateFeedOwner, UpdateFeedRepository)),
            new DownloadLauncherUpdateUseCase(new HttpUpdatePackageDownloader(storagePaths)),
            new LauncherUpdateInstaller(),
            Assembly.GetExecutingAssembly().GetName().Version ?? new Version(0, 0, 0));
        var operations = new GameOperationViewModel(
            new SelectGameInstallationUseCase(installationDetector, settingsRepository),
            new PrepareTranslationPlanUseCase(buildInstallPlan, installedFileStateReader),
            new InstallTranslationUseCase(buildInstallPlan, installExecutor, operationLock, operationLogger),
            new UpdateTranslationUseCase(buildInstallPlan, installExecutor, operationLock, operationLogger),
            new UninstallTranslationUseCase(
                receiptRepository,
                new BuildUninstallPlanUseCase(installedFileStateReader),
                uninstallExecutor,
                operationLock,
                operationLogger),
            new WindowsGameFolderPicker(),
            new WindowsGameShell());

        return new GameLibraryViewModel(
            loadCatalogUseCase,
            checkGameStatusUseCase,
            artworkResolver ?? new GameArtworkResolver(),
            new GamePresentationResolver(),
            operations,
            settings,
            updateViewModel);
    }

    private static IReadOnlyList<string> FindGamesRoots()
    {
        var roots = new List<string>();
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory);
             directory is not null;
             directory = directory.Parent)
        {
            var candidate = Path.Combine(directory.FullName, "games");
            if (roots.Count == 0 && Directory.Exists(candidate))
            {
                roots.Add(candidate);
            }

            // Khi chạy trong source, bổ sung catalog dự án mà vẫn ưu tiên các gói cạnh executable.
            if (File.Exists(Path.Combine(directory.FullName, "Launcher", "GameTranslationLauncher.sln")))
            {
                roots.Add(candidate);
                break;
            }
        }

        return roots.Count > 0 ? roots : [Path.Combine(AppContext.BaseDirectory, "games")];
    }
}
