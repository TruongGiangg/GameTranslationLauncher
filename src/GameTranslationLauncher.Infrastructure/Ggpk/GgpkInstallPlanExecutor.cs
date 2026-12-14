using GameTranslationLauncher.Application.Installation;
using GameTranslationLauncher.Domain.Installation;
using GameTranslationLauncher.Infrastructure.FileSystem;
using GameTranslationLauncher.Infrastructure.Persistence;

namespace GameTranslationLauncher.Infrastructure.Ggpk;

/// <summary>
/// Cài/cập nhật package có destination bên trong Content.ggpk; plan chỉ có file thường được chuyển
/// nguyên cho executor file system.
/// </summary>
public sealed class GgpkInstallPlanExecutor : IInstallPlanExecutor
{
    private readonly IInstallPlanExecutor fileSystemExecutor;
    private readonly GgpkPatcherTool tool;
    private readonly IInstallationReceiptRepository receiptRepository;
    private readonly LauncherStoragePaths storagePaths;
    private readonly string launcherVersion;

    public GgpkInstallPlanExecutor(
        IInstallPlanExecutor fileSystemExecutor,
        GgpkPatcherTool tool,
        IInstallationReceiptRepository receiptRepository,
        LauncherStoragePaths storagePaths,
        string launcherVersion = "0.1.0")
    {
        this.fileSystemExecutor = fileSystemExecutor;
        this.tool = tool;
        this.receiptRepository = receiptRepository;
        this.storagePaths = storagePaths;
        this.launcherVersion = launcherVersion;
    }

    public async Task<InstallationReceipt> ExecuteAsync(
        InstallPlan plan,
        IProgress<InstallationProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(plan);
        var destinations = plan.Files.Select(file => file.PackageFile.Destination)
            .Concat(plan.RemovedFiles.Select(file => file.PreviousFile.Destination))
            .ToArray();
        if (!destinations.Any(GgpkContainerPath.IsContainerPath))
        {
            return await fileSystemExecutor.ExecuteAsync(plan, progress, cancellationToken);
        }

        var containerFile = ValidatePlan(plan, destinations);
        if (RunningProcessDetector.IsAnyRunning(plan.AvailablePackage.Package.InstallDetection.BlockedProcessNames))
        {
            throw new InstallationOperationException(
                InstallationErrorCode.FileInUse,
                "Game đang chạy. Hãy tắt game rồi thử lại.");
        }

        var workDirectory = Path.Combine(storagePaths.RootDirectory, "staging", plan.OperationId.ToString("N"));
        var createdBackups = new List<string>();
        var patchStarted = false;
        try
        {
            Report(progress, InstallationProgressStage.BackingUp, "Đang sao lưu file gốc từ Content.ggpk.");
            await BackupOriginalsAsync(plan, containerFile, workDirectory, createdBackups, cancellationToken);

            Report(progress, InstallationProgressStage.Staging, "Đang chuẩn bị file Việt hóa.");
            using var batch = new GgpkPatchBatch(tool, containerFile, Path.Combine(workDirectory, "patch"));
            await StageAsync(plan, batch, cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();

            Report(progress, InstallationProgressStage.Installing, $"Đang ghi {batch.Count} file vào Content.ggpk.");
            patchStarted = true;
            await batch.PatchAndVerifyAsync(done => ReportFiles(progress, InstallationProgressStage.Installing, done, batch.Count));

            var receipt = InstallationReceiptFactory.Create(plan, [], launcherVersion);
            await receiptRepository.SaveAsync(receipt, CancellationToken.None);
            Report(progress, InstallationProgressStage.Completed, "Đã ghi bản Việt hóa vào Content.ggpk.");
            return receipt;
        }
        catch (Exception exception) when (exception is not InstallationOperationException { ErrorCode: InstallationErrorCode.RollbackFailed })
        {
            if (patchStarted)
            {
                await RollbackAsync(plan, containerFile, workDirectory, progress, exception);
            }

            OriginalFileBackupStore.TryDelete(createdBackups);
            throw exception switch
            {
                InstallationOperationException or OperationCanceledException => exception,
                UnauthorizedAccessException => new InstallationOperationException(
                    InstallationErrorCode.AccessDenied, "Launcher không có quyền ghi Content.ggpk.", exception),
                _ => new InstallationOperationException(
                    InstallationErrorCode.Unexpected, "Ghi Content.ggpk thất bại; đã khôi phục file gốc.", exception)
            };
        }
        finally
        {
            TryDeleteDirectory(workDirectory);
        }
    }

    private static string ValidatePlan(InstallPlan plan, IReadOnlyList<string> destinations)
    {
        if (!destinations.All(GgpkContainerPath.IsContainerPath))
        {
            throw new InstallationOperationException(
                InstallationErrorCode.Validation,
                "Package không được trộn file thường với file trong ggpk.");
        }

        var containers = destinations
            .Select(destination => GgpkContainerPath.Parse(plan.Installation.GameRoot, destination).ContainerFile)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
        // Ggpk chỉ thay được file đã có: không thể thêm file mới hay xóa file khỏi container.
        if (containers.Length != 1
            || plan.Files.Any(file => file.Action == InstallFileAction.Create)
            || plan.RemovedFiles.Any(file => file.Action == RemovedFileAction.DeleteOwned))
        {
            throw new InstallationOperationException(
                InstallationErrorCode.Validation,
                "Package ggpk chỉ được thay file đã có trong đúng một Content.ggpk.");
        }

        return containers[0];
    }

    private async Task BackupOriginalsAsync(
        InstallPlan plan,
        string containerFile,
        string workDirectory,
        ICollection<string> createdBackups,
        CancellationToken cancellationToken)
    {
        var files = plan.Files.Where(file => file.Action == InstallFileAction.ReplaceExternal).ToArray();
        if (files.Length == 0)
        {
            return;
        }

        var originals = Path.Combine(workDirectory, "originals");
        var inner = files.Select(file => GgpkContainerPath.Parse(plan.Installation.GameRoot, file.PackageFile.Destination)).ToArray();
        await tool.ExtractAsync(
            containerFile,
            originals,
            inner.Select(path => path.HashPrefix).Distinct(StringComparer.OrdinalIgnoreCase).ToArray(),
            cancellationToken);

        for (var index = 0; index < files.Length; index++)
        {
            var file = files[index];
            var extracted = Path.Combine(originals, inner[index].InnerPath.Replace('/', Path.DirectorySeparatorChar));
            var backupPath = storagePaths.GetBackupPath(
                plan.Installation.GameId,
                plan.Installation.InstallationId,
                file.BackupRelativePath!);
            Directory.CreateDirectory(Path.GetDirectoryName(backupPath)!);
            File.Copy(extracted, backupPath, overwrite: true);
            createdBackups.Add(backupPath);
            var hash = await Sha256File.ComputeAsync(backupPath, cancellationToken);
            if (!string.Equals(hash, file.OriginalFileState!.Sha256, StringComparison.OrdinalIgnoreCase)
                || new FileInfo(backupPath).Length != file.OriginalFileState.SizeBytes)
            {
                throw new InstallationOperationException(
                    InstallationErrorCode.Conflict,
                    $"'{file.PackageFile.Destination}' đã đổi kể từ lúc kiểm tra; hãy kiểm tra lại trạng thái.");
            }
        }
    }

    private async Task StageAsync(InstallPlan plan, GgpkPatchBatch batch, CancellationToken cancellationToken)
    {
        foreach (var file in plan.Files.Where(file => file.Action != InstallFileAction.Preserve))
        {
            await batch.AddAsync(
                SafePackagePathResolver.Resolve(plan.AvailablePackage.ManifestPath, file.PackageFile.Source),
                GgpkContainerPath.Parse(plan.Installation.GameRoot, file.PackageFile.Destination).InnerPath,
                file.PackageFile.Sha256,
                file.PackageFile.SizeBytes,
                cancellationToken);
        }

        foreach (var removal in plan.RemovedFiles.Where(file => file.Action == RemovedFileAction.RestoreBackup))
        {
            await AddBackupAsync(plan.Installation.GameId, plan.Installation.InstallationId, plan.Installation.GameRoot, removal.PreviousFile, batch, cancellationToken);
        }
    }

    private async Task AddBackupAsync(
        string gameId,
        Guid installationId,
        string gameRoot,
        InstalledFileReceipt file,
        GgpkPatchBatch batch,
        CancellationToken cancellationToken)
    {
        if (file.BackupRelativePath is null || file.OriginalSha256 is null || file.OriginalSizeBytes is null)
        {
            throw new InstallationOperationException(
                InstallationErrorCode.Conflict,
                $"Receipt thiếu backup cho '{file.Destination}'.");
        }

        await batch.AddAsync(
            storagePaths.GetBackupPath(gameId, installationId, file.BackupRelativePath),
            GgpkContainerPath.Parse(gameRoot, file.Destination).InnerPath,
            file.OriginalSha256,
            file.OriginalSizeBytes.Value,
            cancellationToken);
    }

    /// <summary>
    /// NOTE(ggpk-rollback): file trong ggpk không có journal như file thường; rollback trả mọi file
    /// đã có backup về bản gốc rồi xóa receipt cũ, để trạng thái cuối là "chưa cài" nhất quán.
    /// </summary>
    private async Task RollbackAsync(
        InstallPlan plan,
        string containerFile,
        string workDirectory,
        IProgress<InstallationProgress>? progress,
        Exception originalException)
    {
        Report(progress, InstallationProgressStage.RollingBack, "Đang khôi phục file gốc trong Content.ggpk.");
        try
        {
            using var batch = new GgpkPatchBatch(tool, containerFile, Path.Combine(workDirectory, "rollback"));
            var owned = plan.Files
                .Select(file => file.PreviousFile ?? InstallationReceiptFactory.CreateFileReceipt(file))
                .Concat(plan.RemovedFiles.Select(removal => removal.PreviousFile))
                .Where(file => file.Ownership == InstalledFileOwnership.Replaced);
            foreach (var file in owned)
            {
                await AddBackupAsync(plan.Installation.GameId, plan.Installation.InstallationId, plan.Installation.GameRoot, file, batch, CancellationToken.None);
            }

            await batch.PatchAndVerifyAsync();
            if (plan.PreviousReceipt is not null)
            {
                await receiptRepository.DeleteAsync(plan.Installation.GameId, plan.Installation.InstallationId, CancellationToken.None);
            }
        }
        catch (Exception rollbackException)
        {
            throw new InstallationOperationException(
                InstallationErrorCode.RollbackFailed,
                "Ghi Content.ggpk thất bại và không khôi phục được. Hãy mở launcher của game và chạy Check files.",
                new AggregateException(originalException, rollbackException));
        }
    }

    private static void Report(IProgress<InstallationProgress>? progress, InstallationProgressStage stage, string message) =>
        progress?.Report(new InstallationProgress(stage, 0, 1, message));

    internal static void ReportFiles(IProgress<InstallationProgress>? progress, InstallationProgressStage stage, int done, int total) =>
        progress?.Report(done < total
            ? new InstallationProgress(stage, done, total, $"Đang ghi {done}/{total} file vào Content.ggpk.")
            : new InstallationProgress(InstallationProgressStage.Verifying, total, total, "Đang xác minh file trong Content.ggpk."));

    private static void TryDeleteDirectory(string directory)
    {
        try
        {
            if (Directory.Exists(directory))
            {
                Directory.Delete(directory, recursive: true);
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // Thư mục tạm riêng của operation.
        }
    }
}
