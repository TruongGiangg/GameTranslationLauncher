using GameTranslationLauncher.Application.Catalog;
using GameTranslationLauncher.Domain.Installation;
using GameTranslationLauncher.Domain.Packages;
using GameTranslationLauncher.Domain.Settings;

namespace GameTranslationLauncher.Application.Installation;

/// <summary>
/// Ghép package, receipt và file thực tế để xác định trạng thái cài đặt hiện tại.
/// </summary>
public sealed class DetectInstallationStatusUseCase
{
    private readonly IGameInstallationDetector installationDetector;
    private readonly IInstallationReceiptRepository receiptRepository;
    private readonly IInstalledFileStateReader fileStateReader;

    public DetectInstallationStatusUseCase(
        IGameInstallationDetector installationDetector,
        IInstallationReceiptRepository receiptRepository,
        IInstalledFileStateReader fileStateReader)
    {
        this.installationDetector = installationDetector;
        this.receiptRepository = receiptRepository;
        this.fileStateReader = fileStateReader;
    }

    public async Task<InstallationStatus> ExecuteAsync(
        AvailableGamePackage availablePackage,
        GameInstallationSetting? installation,
        CancellationToken cancellationToken = default)
    {
        if (installation is null)
        {
            return InstallationStatus.Unknown;
        }

        var isMatchingGame = await installationDetector.IsMatchAsync(
            installation.GameRoot,
            availablePackage.Package.InstallDetection,
            cancellationToken);
        if (!isMatchingGame)
        {
            return InstallationStatus.Unknown;
        }

        var receipt = await receiptRepository.FindAsync(
            availablePackage.Package.GameId,
            installation.InstallationId,
            cancellationToken);
        if (receipt is null)
        {
            return await DetectWithoutReceiptAsync(
                availablePackage.Package,
                installation.GameRoot,
                cancellationToken);
        }

        if (!ReceiptMatchesInstallation(receipt, installation, availablePackage.Package.GameId))
        {
            return InstallationStatus.Unknown;
        }

        var fileStatus = await CheckReceiptFilesAsync(receipt, availablePackage.Package, cancellationToken);
        if (fileStatus != InstallationStatus.Installed)
        {
            return fileStatus;
        }

        var availableVersion = Version.Parse(availablePackage.Package.PackageVersion);
        var installedVersion = Version.Parse(receipt.PackageVersion);
        if (availableVersion > installedVersion)
        {
            return InstallationStatus.UpdateAvailable;
        }

        if (availableVersion == installedVersion
            && !string.Equals(
                availablePackage.ManifestSha256,
                receipt.PackageManifestSha256,
                StringComparison.OrdinalIgnoreCase))
        {
            return InstallationStatus.Conflict;
        }

        return InstallationStatus.Installed;
    }

    private async Task<InstallationStatus> DetectWithoutReceiptAsync(
        GamePackage package,
        string gameRoot,
        CancellationToken cancellationToken)
    {
        var status = InstallationStatus.NotInstalled;
        foreach (var file in GamePackageFileEnumerator.Enumerate(package))
        {
            var state = await fileStateReader.ReadAsync(gameRoot, file.Destination, cancellationToken);
            if (!state.Exists)
            {
                continue;
            }

            if (file.Role == PackageFileRole.Prerequisite
                && state.SizeBytes == file.SizeBytes
                && string.Equals(state.Sha256, file.Sha256, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            // NOTE: file gốc của game mà package được phép thay thế không phải xung đột.
            if (file.IsOriginalFile(state.Sha256))
            {
                continue;
            }

            if (file.IsGgpkDestination() && file.HasUnknownGameHash(state.Sha256))
            {
                return InstallationStatus.GameUpdated;
            }

            status = InstallationStatus.Conflict;
        }

        return status;
    }

    private async Task<InstallationStatus> CheckReceiptFilesAsync(
        InstallationReceipt receipt,
        GamePackage package,
        CancellationToken cancellationToken)
    {
        var payload = package.PayloadFiles.ToDictionary(file => file.Destination, StringComparer.OrdinalIgnoreCase);
        var isNewerPackage = Version.Parse(package.PackageVersion) > Version.Parse(receipt.PackageVersion);
        var status = InstallationStatus.Installed;
        foreach (var file in receipt.Files)
        {
            var state = await fileStateReader.ReadAsync(
                receipt.GameRoot,
                file.Destination,
                cancellationToken);
            if (!state.Exists
                || state.SizeBytes != file.InstalledSizeBytes
                || !string.Equals(state.Sha256, file.InstalledSha256, StringComparison.OrdinalIgnoreCase))
            {
                if (state.Exists
                    && !string.Equals(state.Sha256, file.InstalledSha256, StringComparison.OrdinalIgnoreCase)
                    && payload.TryGetValue(file.Destination, out var target)
                    && target.HasUnknownGameHash(state.Sha256))
                {
                    return InstallationStatus.GameUpdated;
                }

                // Game updated and the newer package already supports its new originals: let the version check offer the update.
                if (isNewerPackage
                    && InstallPlanFileClassifier.IsReplacedByGameUpdate(file, payload.GetValueOrDefault(file.Destination), state))
                {
                    continue;
                }

                // Steam có thể chỉ thay một phần gói. Kiểm tra tiếp để ưu tiên GameUpdated.
                status = InstallationStatus.Damaged;
            }
        }

        return status;
    }

    private static bool ReceiptMatchesInstallation(
        InstallationReceipt receipt,
        GameInstallationSetting installation,
        string gameId)
    {
        return receipt.InstallationId == installation.InstallationId
            && string.Equals(receipt.GameId, gameId, StringComparison.OrdinalIgnoreCase)
            && string.Equals(receipt.GameRoot, installation.GameRoot, StringComparison.OrdinalIgnoreCase);
    }

}
