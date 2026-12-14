using GameTranslationLauncher.Application.Installation;
using GameTranslationLauncher.Infrastructure.FileSystem;
using GameTranslationLauncher.Infrastructure.Persistence;

namespace GameTranslationLauncher.Infrastructure.Ggpk;

/// <summary>
/// Gỡ package ggpk bằng cách ghi lại bản gốc đã backup vào Content.ggpk; receipt chỉ bị xóa sau khi
/// hash bên trong container khớp bản gốc.
/// </summary>
public sealed class GgpkUninstallPlanExecutor : IUninstallPlanExecutor
{
    private readonly IUninstallPlanExecutor fileSystemExecutor;
    private readonly GgpkPatcherTool tool;
    private readonly IInstallationReceiptRepository receiptRepository;
    private readonly LauncherStoragePaths storagePaths;

    public GgpkUninstallPlanExecutor(
        IUninstallPlanExecutor fileSystemExecutor,
        GgpkPatcherTool tool,
        IInstallationReceiptRepository receiptRepository,
        LauncherStoragePaths storagePaths)
    {
        this.fileSystemExecutor = fileSystemExecutor;
        this.tool = tool;
        this.receiptRepository = receiptRepository;
        this.storagePaths = storagePaths;
    }

    public async Task ExecuteAsync(
        UninstallPlan plan,
        IProgress<InstallationProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(plan);
        if (!plan.Files.Any(file => GgpkContainerPath.IsContainerPath(file.PreviousFile.Destination)))
        {
            await fileSystemExecutor.ExecuteAsync(plan, progress, cancellationToken);
            return;
        }

        var receipt = plan.Receipt;
        var restores = plan.Files.Where(file => file.Action == RemovedFileAction.RestoreBackup).ToArray();
        var containers = plan.Files
            .Select(file => GgpkContainerPath.Parse(receipt.GameRoot, file.PreviousFile.Destination).ContainerFile)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
        if (containers.Length != 1 || plan.Files.Any(file => file.Action == RemovedFileAction.DeleteOwned))
        {
            throw new InstallationOperationException(
                InstallationErrorCode.Validation,
                "Receipt ggpk chỉ được khôi phục file gốc trong đúng một Content.ggpk.");
        }

        var workDirectory = Path.Combine(storagePaths.RootDirectory, "staging", plan.OperationId.ToString("N"));
        using var batch = new GgpkPatchBatch(tool, containers[0], workDirectory);
        progress?.Report(new InstallationProgress(InstallationProgressStage.Staging, 0, 1, "Đang chuẩn bị file gốc."));
        var backupPaths = new List<string>();
        foreach (var file in restores.Select(removal => removal.PreviousFile))
        {
            if (file.BackupRelativePath is null || file.OriginalSha256 is null || file.OriginalSizeBytes is null)
            {
                throw new InstallationOperationException(
                    InstallationErrorCode.Conflict,
                    $"Receipt thiếu backup cho '{file.Destination}'.");
            }

            var backupPath = storagePaths.GetBackupPath(receipt.GameId, receipt.InstallationId, file.BackupRelativePath);
            backupPaths.Add(backupPath);
            await batch.AddAsync(
                backupPath,
                GgpkContainerPath.Parse(receipt.GameRoot, file.Destination).InnerPath,
                file.OriginalSha256,
                file.OriginalSizeBytes.Value,
                cancellationToken);
        }

        cancellationToken.ThrowIfCancellationRequested();
        progress?.Report(new InstallationProgress(
            InstallationProgressStage.Uninstalling, 0, 1, $"Đang ghi lại {batch.Count} file gốc vào Content.ggpk."));
        try
        {
            await batch.PatchAndVerifyAsync(done => GgpkInstallPlanExecutor.ReportFiles(progress, InstallationProgressStage.Uninstalling, done, batch.Count));
        }
        catch (Exception exception) when (exception is not InstallationOperationException)
        {
            // Receipt còn nguyên nên lần gỡ sau vẫn chạy lại được; Check files của game là đường lui cuối.
            throw new InstallationOperationException(
                InstallationErrorCode.Unexpected,
                "Không ghi lại được file gốc vào Content.ggpk. Thử lại, hoặc chạy Check files trong launcher của game.",
                exception);
        }

        await receiptRepository.DeleteAsync(receipt.GameId, receipt.InstallationId, CancellationToken.None);
        OriginalFileBackupStore.TryDelete(backupPaths);
        progress?.Report(new InstallationProgress(InstallationProgressStage.Completed, 1, 1, "Đã gỡ bản Việt hóa."));
    }
}
