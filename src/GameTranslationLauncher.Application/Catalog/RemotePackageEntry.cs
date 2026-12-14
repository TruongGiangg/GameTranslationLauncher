namespace GameTranslationLauncher.Application.Catalog;

public sealed record RemotePackageEntry(
    string GameId,
    string PackageVersion,
    string ManifestUrl,
    string ManifestSha256,
    string PayloadUrl,
    string PayloadSha256,
    long SizeBytes);
