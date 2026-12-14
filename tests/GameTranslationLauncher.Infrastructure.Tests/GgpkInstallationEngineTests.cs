using System.Security.Cryptography;
using System.Text;
using GameTranslationLauncher.Application.Catalog;
using GameTranslationLauncher.Application.Installation;
using GameTranslationLauncher.Domain.Packages;
using GameTranslationLauncher.Domain.Settings;
using GameTranslationLauncher.Infrastructure.FileSystem;
using GameTranslationLauncher.Infrastructure.Ggpk;
using GameTranslationLauncher.Infrastructure.Persistence;

namespace GameTranslationLauncher.Infrastructure.Tests;

/// <summary>
/// Chạy executor ggpk với một tool giả: "Content.ggpk" là file thật, nội dung bên trong nằm ở
/// thư mục "Content.ggpk.d"; tool giả có cùng giao diện dòng lệnh hash/extract/patch như poe2-ggpk-cli.
/// </summary>
[TestClass]
public sealed class GgpkInstallationEngineTests
{
    private const string Inner = "data/balance/thai/clientstrings.datc64";
    private const string Destination = "Content.ggpk/" + Inner;
    private static readonly byte[] Original = Encoding.UTF8.GetBytes("thai original");
    private static readonly byte[] Vietnamese = Encoding.UTF8.GetBytes("tiếng Việt");

    [TestMethod]
    public async Task InstallThenUninstall_WhenOriginalMatches_PatchesAndRestoresContainer()
    {
        using var context = new GgpkContext();
        var package = context.CreatePackage(Hash(Original));

        var installed = await context.Install.ExecuteAsync(context.Request(package));
        Assert.IsTrue(installed.Succeeded, installed.Message);
        CollectionAssert.AreEqual(Vietnamese, context.ReadInner());
        var status = await context.Detect(package);
        Assert.AreEqual(Domain.Installation.InstallationStatus.Installed, status);

        var removed = await context.Uninstall.ExecuteAsync("poe2-test", context.Installation.InstallationId);
        Assert.IsTrue(removed.Succeeded, removed.Message);
        CollectionAssert.AreEqual(Original, context.ReadInner());
        Assert.IsNull(await context.Receipts.FindAsync("poe2-test", context.Installation.InstallationId));
    }

    [TestMethod]
    public async Task Install_WhenGameUpdatedTheFile_RefusesAndLeavesContainerUntouched()
    {
        using var context = new GgpkContext();
        var package = context.CreatePackage(Hash(Encoding.UTF8.GetBytes("older game build")));

        Assert.AreEqual(Domain.Installation.InstallationStatus.GameUpdated, await context.Detect(package));
        var result = await context.Install.ExecuteAsync(context.Request(package) with
        {
            ApprovedReplacementDestinations = new HashSet<string> { Destination }
        });

        Assert.IsFalse(result.Succeeded);
        Assert.AreEqual(InstallationErrorCode.Conflict, result.ErrorCode);
        CollectionAssert.AreEqual(Original, context.ReadInner());
    }

    [TestMethod]
    public async Task Install_WhenPatchFailsHalfway_RestoresOriginalAndWritesNoReceipt()
    {
        using var context = new GgpkContext();
        var package = context.CreatePackage(Hash(Original));
        context.FailNextPatch();

        var result = await context.Install.ExecuteAsync(context.Request(package));

        Assert.IsFalse(result.Succeeded);
        CollectionAssert.AreEqual(Original, context.ReadInner());
        Assert.IsNull(await context.Receipts.FindAsync("poe2-test", context.Installation.InstallationId));
    }

    [TestMethod]
    public async Task Uninstall_AfterGameUpdate_OnlyForgetsReceipt()
    {
        using var context = new GgpkContext();
        var package = context.CreatePackage(Hash(Original));
        Assert.IsTrue((await context.Install.ExecuteAsync(context.Request(package))).Succeeded);
        var updated = Encoding.UTF8.GetBytes("new game build");
        context.UpdateGame(updated);

        Assert.AreEqual(Domain.Installation.InstallationStatus.GameUpdated, await context.Detect(package));
        var result = await context.Uninstall.ExecuteAsync("poe2-test", context.Installation.InstallationId, forgetReceiptOnly: true);

        Assert.IsTrue(result.Succeeded, result.Message);
        Assert.IsNull(await context.Receipts.FindAsync("poe2-test", context.Installation.InstallationId));
        CollectionAssert.AreEqual(updated, context.ReadInner());
        Assert.AreEqual(Domain.Installation.InstallationStatus.GameUpdated, await context.Detect(package));
    }

    private static string Hash(byte[] content) => Convert.ToHexStringLower(SHA256.HashData(content));

    private sealed class GgpkContext : IDisposable
    {
        private const string FakeTool = """
            param([string]$Ggpk, [string]$Command, [Parameter(ValueFromRemainingArguments = $true)][string[]]$Rest)
            $root = "$Ggpk.d"
            function Get-Inner { Get-ChildItem $root -Recurse -File | ForEach-Object { [pscustomobject]@{ Rel = $_.FullName.Substring($root.Length + 1).Replace('\', '/'); File = $_ } } }
            switch ($Command) {
              'hash' { Get-Inner | Where-Object { $r = $_.Rel; $Rest | Where-Object { $r.StartsWith($_) } } | ForEach-Object { "$($_.Rel)`t$($_.File.Length)`t$((Get-FileHash $_.File.FullName).Hash.ToLower())" } }
              'extract' { $out = $Rest[0]; Get-Inner | Where-Object { $r = $_.Rel; $Rest[1..99] | Where-Object { $r.StartsWith($_) } } | ForEach-Object { $t = Join-Path $out $_.Rel; New-Item -ItemType Directory -Force (Split-Path $t) | Out-Null; Copy-Item $_.File.FullName $t } }
              'patch' {
                $src = $Rest[0]
                Get-ChildItem $src -Recurse -File | ForEach-Object {
                  $t = Join-Path $root $_.FullName.Substring($src.Length + 1)
                  if (-not (Test-Path $t)) { exit 5 }
                  Copy-Item $_.FullName $t -Force
                }
                (Get-Item $Ggpk).LastWriteTimeUtc = [DateTime]::UtcNow
                if (Test-Path "$Ggpk.fail-once") { Remove-Item "$Ggpk.fail-once"; exit 9 }
              }
            }
            exit 0
            """;

        private readonly TemporaryDirectory directory = new();

        public GgpkContext()
        {
            var gameRoot = directory.GetPath("game");
            ContainerPath = Path.Combine(gameRoot, "Content.ggpk");
            Directory.CreateDirectory(gameRoot);
            File.WriteAllText(ContainerPath, "container");
            var innerPath = InnerFilePath;
            Directory.CreateDirectory(Path.GetDirectoryName(innerPath)!);
            File.WriteAllBytes(innerPath, Original);

            var toolDirectory = directory.GetPath("tool");
            Directory.CreateDirectory(toolDirectory);
            File.WriteAllText(Path.Combine(toolDirectory, "fake.ps1"), FakeTool);
            var toolPath = Path.Combine(toolDirectory, "fake-ggpk-cli.cmd");
            File.WriteAllText(toolPath, "@powershell -NoProfile -ExecutionPolicy Bypass -File \"%~dp0fake.ps1\" %*\r\n");

            Installation = new GameInstallationSetting("poe2-test", Guid.NewGuid(), gameRoot, DateTimeOffset.UtcNow);
            var storage = new LauncherStoragePaths(directory.GetPath("state"));
            Receipts = new JsonInstallationReceiptRepository(storage);
            var tool = new GgpkPatcherTool(toolPath);
            var reader = new GgpkAwareInstalledFileStateReader(new Sha256InstalledFileStateReader(), tool);
            var verifier = new Sha256PackageIntegrityVerifier();
            var detector = new FileSystemGameInstallationDetector();
            var logger = new NullInstallationOperationLogger();
            var gate = new InstallationOperationLock();
            var plan = new BuildInstallPlanUseCase(detector, Receipts, reader, verifier);
            var install = new GgpkInstallPlanExecutor(
                new FileSystemInstallPlanExecutor(new FileSystemInstallPlanPreflight(verifier, storage), Receipts, storage, logger),
                tool,
                Receipts,
                storage);
            var uninstall = new GgpkUninstallPlanExecutor(
                new FileSystemUninstallPlanExecutor(new FileSystemUninstallPlanPreflight(storage), Receipts, storage, logger),
                tool,
                Receipts,
                storage);
            Install = new InstallTranslationUseCase(plan, install, gate, logger);
            Uninstall = new UninstallTranslationUseCase(Receipts, new BuildUninstallPlanUseCase(reader), uninstall, gate, logger);
            DetectStatus = new DetectInstallationStatusUseCase(detector, Receipts, reader);
        }

        public string ContainerPath { get; }

        public GameInstallationSetting Installation { get; }

        public JsonInstallationReceiptRepository Receipts { get; }

        public InstallTranslationUseCase Install { get; }

        public UninstallTranslationUseCase Uninstall { get; }

        private DetectInstallationStatusUseCase DetectStatus { get; }

        private string InnerFilePath =>
            Path.Combine(ContainerPath + ".d", Inner.Replace('/', Path.DirectorySeparatorChar));

        public AvailableGamePackage CreatePackage(string originalSha256)
        {
            var packageRoot = directory.GetPath("package");
            Directory.CreateDirectory(Path.Combine(packageRoot, "payload"));
            File.WriteAllBytes(Path.Combine(packageRoot, "payload", "clientstrings.datc64"), Vietnamese);
            var manifestPath = Path.Combine(packageRoot, "launcher-package.json");
            File.WriteAllText(manifestPath, "test-manifest");
            var package = new GamePackage(
                1,
                "poe2-test",
                "PoE2 test",
                "1.0.0",
                "vi",
                new DateOnly(2026, 12, 14),
                new GameInstallDetection([new GameDetectionMarker("Content.ggpk", GameDetectionMarkerKind.File)], []),
                [new GamePackageFile(
                    "payload/clientstrings.datc64",
                    Destination,
                    Hash(Vietnamese),
                    Vietnamese.LongLength,
                    PackageFileRole.Translation,
                    OriginalSha256: [originalSha256])],
                []);
            return new AvailableGamePackage(package, manifestPath, Hash(File.ReadAllBytes(manifestPath)));
        }

        public ApplyTranslationRequest Request(AvailableGamePackage package) =>
            new(package, Installation, new HashSet<string>(), new HashSet<string>());

        public async Task<Domain.Installation.InstallationStatus> Detect(AvailableGamePackage package) =>
            await DetectStatus.ExecuteAsync(package, Installation);

        public void UpdateGame(byte[] content)
        {
            File.WriteAllBytes(InnerFilePath, content);
            File.SetLastWriteTimeUtc(ContainerPath, File.GetLastWriteTimeUtc(ContainerPath).AddSeconds(2));
        }

        public byte[] ReadInner() => File.ReadAllBytes(InnerFilePath);

        public void FailNextPatch() => File.WriteAllText(ContainerPath + ".fail-once", "");

        public void Dispose() => directory.Dispose();
    }
}
