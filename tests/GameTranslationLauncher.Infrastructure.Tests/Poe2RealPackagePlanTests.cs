using GameTranslationLauncher.Application.Installation;
using GameTranslationLauncher.Domain.Settings;
using GameTranslationLauncher.Infrastructure.Catalog;
using GameTranslationLauncher.Infrastructure.FileSystem;
using GameTranslationLauncher.Infrastructure.Ggpk;
using GameTranslationLauncher.Infrastructure.Persistence;

namespace GameTranslationLauncher.Infrastructure.Tests;

/// <summary>
/// Kiểm tra thủ công trên máy có game thật, chỉ đọc: đặt POE2_LAUNCHER_MANIFEST, POE2_GAME_ROOT và
/// POE2_GGPK_CLI rồi chạy với filter "Poe2RealPackage". Không có biến môi trường thì test bị bỏ qua.
/// </summary>
[TestClass]
public sealed class Poe2RealPackagePlanTests
{
    [TestMethod]
    public async Task BuildInstallPlan_OnRealGame_ReplacesOnlyOriginalFiles()
    {
        var manifest = Environment.GetEnvironmentVariable("POE2_LAUNCHER_MANIFEST");
        var gameRoot = Environment.GetEnvironmentVariable("POE2_GAME_ROOT");
        var cli = Environment.GetEnvironmentVariable("POE2_GGPK_CLI");
        if (manifest is null || gameRoot is null || cli is null)
        {
            Assert.Inconclusive("Chỉ chạy thủ công với game thật.");
        }

        using var state = new TemporaryDirectory();
        var package = new Application.Catalog.AvailableGamePackage(
            await new JsonGamePackageRepository().LoadAsync(manifest),
            manifest,
            Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(manifest))));
        var reader = new GgpkAwareInstalledFileStateReader(new Sha256InstalledFileStateReader(), new GgpkPatcherTool(cli));
        var plan = new BuildInstallPlanUseCase(
            new FileSystemGameInstallationDetector(),
            new JsonInstallationReceiptRepository(new LauncherStoragePaths(state.GetPath("state"))),
            reader,
            new Sha256PackageIntegrityVerifier());
        var installation = new GameInstallationSetting(package.Package.GameId, Guid.NewGuid(), gameRoot, DateTimeOffset.UtcNow);
        var request = new ApplyTranslationRequest(package, installation, new HashSet<string>(), new HashSet<string>());

        try
        {
            var result = await plan.BuildInstallAsync(Guid.NewGuid(), request);
            Console.WriteLine($"plan: {result.Files.Count} files, all ReplaceExternal = {result.Files.All(f => f.Action == InstallFileAction.ReplaceExternal)}");
            Assert.IsTrue(result.Files.All(file => file.Action == InstallFileAction.ReplaceExternal));
        }
        catch (InstallationOperationException exception)
        {
            Assert.Fail($"{exception.ErrorCode}: {exception.Message}");
        }
    }
}
