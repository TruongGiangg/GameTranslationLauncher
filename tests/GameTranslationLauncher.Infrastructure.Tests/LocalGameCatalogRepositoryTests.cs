using GameTranslationLauncher.Infrastructure.Catalog;

namespace GameTranslationLauncher.Infrastructure.Tests;

[TestClass]
public sealed class LocalGameCatalogRepositoryTests
{
    [TestMethod]
    public async Task LoadAsync_EmptyGamesRoot_ReturnsEmptyCatalog()
    {
        using var temporaryDirectory = new TemporaryDirectory();
        var repository = CreateRepository(temporaryDirectory.RootPath);

        var result = await repository.LoadAsync();

        Assert.IsEmpty(result.Packages);
        Assert.IsEmpty(result.Errors);
    }

    [TestMethod]
    public async Task LoadAsync_ValidAndInvalidManifests_ReturnsPackageAndIsolatedError()
    {
        using var temporaryDirectory = new TemporaryDirectory();
        AddManifest(temporaryDirectory, "valid-game", File.ReadAllText(TestRepositoryPaths.TinyEdenManifestPath));
        AddManifest(temporaryDirectory, "invalid-game", "{}");
        var repository = CreateRepository(temporaryDirectory.RootPath);

        var result = await repository.LoadAsync();

        Assert.HasCount(1, result.Packages);
        Assert.HasCount(1, result.Errors);
        Assert.AreEqual("tiny-eden", result.Packages[0].Package.GameId);
        StringAssert.Contains(result.Errors[0].ManifestPath, "invalid-game");
    }

    [TestMethod]
    public async Task LoadAsync_MultipleRoots_KeepsPreferredPackageAndAddsMissingGames()
    {
        using var preferred = new TemporaryDirectory();
        using var fallback = new TemporaryDirectory();
        var manifest = File.ReadAllText(TestRepositoryPaths.TinyEdenManifestPath);
        AddManifest(preferred, "tiny-eden", manifest);
        AddManifest(fallback, "tiny-eden", manifest);
        AddManifest(fallback, "planet-zoo-2", manifest.Replace("tiny-eden", "planet-zoo-2"));
        var repository = new LocalGameCatalogRepository(
            new[] { preferred.RootPath, fallback.RootPath }, new JsonGamePackageRepository());

        var result = await repository.LoadAsync();

        Assert.IsEmpty(result.Errors);
        Assert.HasCount(2, result.Packages);
        Assert.AreEqual(
            Path.Combine(preferred.RootPath, "tiny-eden", "dist", "launcher", "launcher-package.json"),
            result.Packages.Single(item => item.Package.GameId == "tiny-eden").ManifestPath);
        Assert.IsTrue(result.Packages.Any(item => item.Package.GameId == "planet-zoo-2"));
    }

    [TestMethod]
    public async Task LoadAsync_MissingPreferredRoot_LoadsFallbackCatalog()
    {
        using var fallback = new TemporaryDirectory();
        AddManifest(fallback, "tiny-eden", File.ReadAllText(TestRepositoryPaths.TinyEdenManifestPath));
        var repository = new LocalGameCatalogRepository(
            new[] { fallback.GetPath("missing"), fallback.RootPath }, new JsonGamePackageRepository());

        var result = await repository.LoadAsync();

        Assert.IsEmpty(result.Errors);
        Assert.HasCount(1, result.Packages);
    }

    [TestMethod]
    public async Task LoadAsync_DuplicateGameWithinRoot_ReportsError()
    {
        using var temporaryDirectory = new TemporaryDirectory();
        var manifest = File.ReadAllText(TestRepositoryPaths.TinyEdenManifestPath);
        AddManifest(temporaryDirectory, "first", manifest);
        AddManifest(temporaryDirectory, "second", manifest);

        var result = await CreateRepository(temporaryDirectory.RootPath).LoadAsync();

        Assert.HasCount(1, result.Packages);
        Assert.HasCount(1, result.Errors);
    }

    private static LocalGameCatalogRepository CreateRepository(string gamesRoot)
    {
        return new LocalGameCatalogRepository(gamesRoot, new JsonGamePackageRepository());
    }

    private static void AddManifest(
        TemporaryDirectory temporaryDirectory,
        string gameFolderName,
        string content)
    {
        var manifestDirectory = temporaryDirectory.GetPath(gameFolderName, "dist", "launcher");
        Directory.CreateDirectory(manifestDirectory);
        File.WriteAllText(Path.Combine(manifestDirectory, "launcher-package.json"), content);
    }
}
