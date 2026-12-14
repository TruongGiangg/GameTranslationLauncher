using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using GameTranslationLauncher.Application.Catalog;
using GameTranslationLauncher.Application.Installation;
using GameTranslationLauncher.Domain.Installation;
using GameTranslationLauncher.Infrastructure.Catalog;
using GameTranslationLauncher.Infrastructure.Persistence;

namespace GameTranslationLauncher.Infrastructure.Tests;

[TestClass]
public sealed class RemotePackageTests
{
    private const string Release = "https://github.com/test/repo/releases/download/packages/";
    private const string Stem = Release + "tiny-eden-1.0.0";
    private static readonly byte[] Manifest = File.ReadAllBytes(TestRepositoryPaths.TinyEdenManifestPath);

    private static string Hash(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));

    private static RemotePackageEntry Entry(byte[] zip) =>
        new("tiny-eden", "1.0.0", Stem + ".json", Hash(Manifest), Stem + ".zip", Hash(zip), zip.Length);

    [TestMethod]
    public async Task CatalogRejectsUnsafeOrAmbiguousEntries()
    {
        using var temp = new TemporaryDirectory();
        var entry = Entry([1]);
        foreach (var invalid in new[]
        {
            entry with { GameId = "../escape" }, entry with { PackageVersion = "1.0" },
            entry with { ManifestUrl = "https://example.org/file" }, entry with { PayloadSha256 = "123" },
            entry with { SizeBytes = 0 }
        })
        {
            using var client = new HttpClient(new Assets([invalid], []));
            var remote = new GitHubPackageRepository("test", "repo", new(temp.RootPath), client);
            await Assert.ThrowsAsync<InvalidDataException>(() => remote.LoadCatalogAsync(default));
        }

        using var duplicateClient = new HttpClient(new Assets([entry, entry], []));
        var duplicate = new GitHubPackageRepository("test", "repo", new(temp.RootPath), duplicateClient);
        await Assert.ThrowsAsync<InvalidDataException>(() => duplicate.LoadCatalogAsync(default));
    }

    [TestMethod]
    public async Task RefreshAddsNewGameAndOnlyOffersHigherVersions()
    {
        using var temp = new TemporaryDirectory();
        var storage = new LauncherStoragePaths(temp.RootPath);
        using var client = new HttpClient(new Assets([Entry([1])], []));
        var remote = new GitHubPackageRepository("test", "repo", storage, client);
        var local = new LocalGameCatalogRepository(temp.RootPath, new JsonGamePackageRepository());
        var load = new LoadGameCatalogUseCase(local, new JsonLauncherSettingsRepository(storage), remote);
        var result = await load.CheckForUpdatesAsync(await load.ExecuteAsync());
        Assert.IsNotNull(result);
        var item = result.Items.Single();
        Assert.AreEqual(InstallationStatus.NotInstalled, item.Status);
        Assert.IsFalse(File.Exists(item.AvailablePackage.ManifestPath));
        Assert.IsNull(await load.CheckForUpdatesAsync(result));
        var older = item.AvailablePackage.Package with { PackageVersion = "0.9.9" };
        var previous = item with { AvailablePackage = item.AvailablePackage with { Package = older, Remote = null } };
        Assert.IsNotNull(await load.CheckForUpdatesAsync(new GameCatalogResult([previous], [])));
        var newer = older with { PackageVersion = "10.0.0" };
        previous = previous with { AvailablePackage = previous.AvailablePackage with { Package = newer } };
        Assert.IsNull(await load.CheckForUpdatesAsync(new GameCatalogResult([previous], [])));
    }

    [TestMethod]
    public async Task BadManifestKeepsOfflineLibrary()
    {
        using var temp = new TemporaryDirectory();
        var storage = new LauncherStoragePaths(temp.RootPath);
        using var client = new HttpClient(new Assets([Entry([1]) with { ManifestSha256 = new string('0', 64) }], []));
        var remote = new GitHubPackageRepository("test", "repo", storage, client);
        var local = new LocalGameCatalogRepository(temp.RootPath, new JsonGamePackageRepository());
        var load = new LoadGameCatalogUseCase(local, new JsonLauncherSettingsRepository(storage), remote);
        Assert.IsNull(await load.CheckForUpdatesAsync(await load.ExecuteAsync()));
    }

    [TestMethod]
    [DataRow("../escape")]
    [DataRow("..\\escape")]
    [DataRow("/rooted")]
    [DataRow("payload/file:stream")]
    [DataRow("hash")]
    [DataRow("size")]
    [DataRow("file")]
    public async Task InvalidDownloadNeverPublishesCache(string failure)
    {
        using var temp = new TemporaryDirectory();
        using var buffer = new MemoryStream();
        using (var zip = new ZipArchive(buffer, ZipArchiveMode.Create, leaveOpen: true))
        {
            zip.CreateEntry(failure);
            using var stream = zip.CreateEntry("launcher-package.json").Open();
            stream.Write(Manifest);
        }

        var bytes = buffer.ToArray();
        var entry = Entry(bytes);
        entry = failure switch
        {
            "hash" => entry with { PayloadSha256 = new string('0', 64) },
            "size" => entry with { SizeBytes = bytes.Length + 1 },
            _ => entry
        };
        using var client = new HttpClient(new Assets([entry], bytes));
        var remote = new GitHubPackageRepository("test", "repo", new(temp.RootPath), client);
        var package = await remote.LoadManifestAsync(entry, default);
        Task Download() => remote.DownloadAsync(package, new Progress<int>(), default);
        if (failure == "file")
        {
            await Assert.ThrowsAsync<InstallationOperationException>(Download);
        }
        else
        {
            await Assert.ThrowsAsync<InvalidDataException>(Download);
        }

        Assert.IsEmpty(Directory.GetFileSystemEntries(temp.RootPath));
    }

    [TestMethod]
    public async Task TamperedFileFailsEvenWithMatchingZipHashAndSize()
    {
        using var temp = new TemporaryDirectory();
        using var buffer = new MemoryStream();
        ZipFile.CreateFromDirectory(Path.GetDirectoryName(TestRepositoryPaths.TinyEdenManifestPath)!, buffer);
        using (var zip = new ZipArchive(buffer, ZipArchiveMode.Update, leaveOpen: true))
        {
            using var stream = zip.Entries.First(item => item.FullName.StartsWith("payload/") && item.Length > 0).Open();
            var first = stream.ReadByte();
            stream.Position = 0;
            stream.WriteByte((byte)(first ^ 1));
        }

        var bytes = buffer.ToArray();
        var entry = Entry(bytes);
        using var client = new HttpClient(new Assets([entry], bytes));
        var remote = new GitHubPackageRepository("test", "repo", new(temp.RootPath), client);
        var package = await remote.LoadManifestAsync(entry, default);
        await Assert.ThrowsAsync<InstallationOperationException>(() =>
            remote.DownloadAsync(package, new Progress<int>(), default));
        Assert.IsFalse(File.Exists(package.ManifestPath));
    }

    [TestMethod]
    public async Task VerifiedCacheWinsOverOlderBundleAndLosesToNewerBundle()
    {
        using var temp = new TemporaryDirectory();
        var storage = new LauncherStoragePaths(temp.RootPath);
        using var buffer = new MemoryStream();
        ZipFile.CreateFromDirectory(Path.GetDirectoryName(TestRepositoryPaths.TinyEdenManifestPath)!, buffer);
        var bytes = buffer.ToArray();
        var entry = Entry(bytes);
        using var client = new HttpClient(new Assets([entry], bytes));
        var remote = new GitHubPackageRepository("test", "repo", storage, client);
        var package = await remote.LoadManifestAsync(entry, default);
        await remote.DownloadAsync(package, new Progress<int>(), default);

        var folder = Directory.CreateDirectory(temp.GetPath("games", "tiny", "dist", "launcher"));
        var manifest = Path.Combine(folder.FullName, "launcher-package.json");
        var local = new LocalGameCatalogRepository([temp.GetPath("games")],
            new JsonGamePackageRepository(), storage.PackagesDirectory);
        var original = File.ReadAllText(TestRepositoryPaths.TinyEdenManifestPath);
        File.WriteAllText(manifest, original.Replace("1.0.0", "0.9.0"));
        Assert.AreEqual(package.ManifestPath, (await local.LoadAsync()).Packages.Single().ManifestPath);
        File.WriteAllText(manifest, original.Replace("1.0.0", "1.10.0"));
        Assert.AreEqual(manifest, (await local.LoadAsync()).Packages.Single().ManifestPath);
    }

    private sealed class Assets(RemotePackageEntry[] entries, byte[] zip) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var bytes = request.RequestUri!.AbsoluteUri switch
            {
                Release + "catalog-v2.json" => JsonSerializer.SerializeToUtf8Bytes(entries, JsonSerializerOptions.Web),
                Stem + ".json" => Manifest,
                Stem + ".zip" => zip,
                _ => throw new HttpRequestException()
            };
            return Task.FromResult(new HttpResponseMessage { Content = new ByteArrayContent(bytes) });
        }
    }
}
