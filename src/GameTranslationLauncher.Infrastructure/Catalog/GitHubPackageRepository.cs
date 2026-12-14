using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using GameTranslationLauncher.Application.Catalog;
using GameTranslationLauncher.Infrastructure.FileSystem;
using GameTranslationLauncher.Infrastructure.Persistence;
using GameTranslationLauncher.Infrastructure.Serialization;

namespace GameTranslationLauncher.Infrastructure.Catalog;

public sealed class GitHubPackageRepository(
    string owner, string repository, LauncherStoragePaths storage, HttpClient client) : IRemotePackageRepository
{
    private static readonly JsonSerializerOptions Options = ContractJsonOptions.Create();
    // Largest real package today is ~330 MB unpacked; 4 GiB blocks zip bombs with wide margin.
    private const long MaxExtractedBytes = 4L * 1024 * 1024 * 1024;
    private readonly string release = $"https://github.com/{owner}/{repository}/releases/download/packages/";

    public async Task<IReadOnlyList<RemotePackageEntry>> LoadCatalogAsync(CancellationToken cancellationToken)
    {
        // catalog-v2: packages that write the English slot need the 1.2.4+ ggpk tool; launchers <= 1.2.3 keep reading catalog.json.
        var bytes = await client.GetByteArrayAsync(release + "catalog-v2.json", cancellationToken).ConfigureAwait(false);
        var entries = JsonSerializer.Deserialize<RemotePackageEntry[]>(bytes, Options)
            ?? throw new InvalidDataException("Danh mục gói trống.");
        var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var entry in entries)
        {
            if (entry is null || !ids.Add(entry.GameId))
            {
                throw new InvalidDataException("Danh mục gói có mục rỗng hoặc trùng game.");
            }

            Validate(entry);
        }

        return entries;
    }

    private void Validate(RemotePackageEntry entry)
    {
        var prefix = $"{release}{entry.GameId}-{entry.PackageVersion}";
        if (!ContractValueValidator.IsGameId(entry.GameId)
            || !ContractValueValidator.IsSemanticVersion(entry.PackageVersion)
            || !ContractValueValidator.IsSha256(entry.ManifestSha256)
            || !ContractValueValidator.IsSha256(entry.PayloadSha256)
            || entry.SizeBytes <= 0
            || entry.ManifestUrl != prefix + ".json"
            || entry.PayloadUrl != prefix + ".zip")
        {
            throw new InvalidDataException($"Mục '{entry.GameId}' trong danh mục gói không hợp lệ.");
        }
    }

    public async Task<AvailableGamePackage> LoadManifestAsync(RemotePackageEntry entry, CancellationToken cancellationToken)
    {
        Validate(entry);
        var bytes = await client.GetByteArrayAsync(entry.ManifestUrl, cancellationToken).ConfigureAwait(false);
        if (Convert.ToHexStringLower(SHA256.HashData(bytes)) != entry.ManifestSha256)
        {
            throw new InvalidDataException("Mô tả gói tải về không khớp hash.");
        }

        using var stream = new MemoryStream(bytes);
        var package = await JsonGamePackageRepository.ReadAsync(stream, entry.ManifestUrl, cancellationToken);
        var executables = package.InstallDetection.MarkerSets.SelectMany(set => set)
            .Where(marker => marker.Path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
            .Select(marker => marker.Path)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var files = package.PayloadFiles.Concat(package.Prerequisites.SelectMany(item => item.Files));
        if (package.GameId != entry.GameId || package.PackageVersion != entry.PackageVersion
            || files.Any(file => executables.Contains(file.Destination.TrimEnd(' ', '.'))))
        {
            throw new InvalidDataException("Mô tả gói không khớp danh mục hoặc ghi đè file chạy của game.");
        }

        var path = Path.Combine(storage.PackagesDirectory, entry.GameId, entry.PackageVersion, "launcher-package.json");
        return new AvailableGamePackage(package, path, entry.ManifestSha256) { Remote = entry };
    }

    public async Task DownloadAsync(AvailableGamePackage package, IProgress<int> progress, CancellationToken cancellationToken)
    {
        var entry = package.Remote ?? throw new InvalidOperationException();
        Validate(entry);
        var target = Path.Combine(storage.PackagesDirectory, entry.GameId, entry.PackageVersion);
        var verifier = new Sha256PackageIntegrityVerifier();
        if (Directory.Exists(target))
        {
            await verifier.VerifyAsync(package, cancellationToken);
            return;
        }

        var staging = Path.Combine(storage.RootDirectory, $"download-{Guid.NewGuid():N}");
        Directory.CreateDirectory(staging);
        try
        {
            var zip = Path.Combine(staging, "payload.zip");
            await SaveArchiveAsync(entry, zip, progress, cancellationToken).ConfigureAwait(false);
            var extracted = Path.Combine(staging, "content");
            await ExtractAsync(zip, extracted, cancellationToken);
            var path = Path.Combine(extracted, "launcher-package.json");
            if (await Sha256File.ComputeAsync(path, cancellationToken) != entry.ManifestSha256)
            {
                throw new InvalidDataException("Mô tả gói trong file nén không khớp hash.");
            }

            var validated = await new JsonGamePackageRepository().LoadAsync(path, cancellationToken);
            await verifier.VerifyAsync(new AvailableGamePackage(validated, path, entry.ManifestSha256), cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            Directory.Move(extracted, target);
        }
        finally
        {
            try
            {
                Directory.Delete(staging, recursive: true);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                // Leftover temp folder is harmless; never let cleanup hide the real download error.
            }
        }
    }

    private async Task SaveArchiveAsync(RemotePackageEntry entry, string path, IProgress<int> progress, CancellationToken token)
    {
        using var response = await client.GetAsync(entry.PayloadUrl, HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        if (response.Content.Headers.ContentLength is long length && length != entry.SizeBytes)
        {
            throw new InvalidDataException("Kích thước gói trên máy chủ không khớp danh mục.");
        }

        await using var input = await response.Content.ReadAsStreamAsync(token);
        await using var output = File.Create(path);
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var buffer = new byte[81920];
        long total = 0;
        var lastPercent = -1;
        int count;
        while ((count = await input.ReadAsync(buffer, token)) > 0)
        {
            total += count;
            if (total > entry.SizeBytes)
            {
                throw new InvalidDataException("Gói tải về lớn hơn kích thước khai báo.");
            }

            hash.AppendData(buffer, 0, count);
            await output.WriteAsync(buffer.AsMemory(0, count), token);
            var percent = (int)(total * 100d / entry.SizeBytes);
            if (percent != lastPercent)
            {
                progress.Report(percent);
                lastPercent = percent;
            }
        }

        if (total != entry.SizeBytes || Convert.ToHexStringLower(hash.GetHashAndReset()) != entry.PayloadSha256)
        {
            throw new InvalidDataException("Gói tải về bị thiếu hoặc không khớp hash. Thử tải lại.");
        }
    }

    private static async Task ExtractAsync(string zip, string directory, CancellationToken token)
    {
        using var archive = ZipFile.OpenRead(zip);
        long extractedBytes = 0;
        foreach (var entry in archive.Entries)
        {
            var name = entry.FullName.TrimEnd('/');
            if (!ContractValueValidator.IsSafeRelativePath(name)
                || name.Split('/').Any(part => part.EndsWith('.') || part.EndsWith(' ')))
            {
                throw new InvalidDataException($"File nén chứa đường dẫn không an toàn: '{entry.FullName}'.");
            }

            extractedBytes += entry.Length;
            if (extractedBytes > MaxExtractedBytes)
            {
                throw new InvalidDataException("Gói giải nén vượt quá giới hạn dung lượng.");
            }
        }

        // The framework also checks canonical destination containment and rejects overwrites.
        await archive.ExtractToDirectoryAsync(directory, token);
    }
}
