namespace GameTranslationLauncher.Domain.Packages;

/// <summary>
/// Mô tả một file tự chứa trong package và vị trí tương đối của nó trong game.
/// </summary>
public sealed record GamePackageFile(
    string Source,
    string Destination,
    string Sha256,
    long SizeBytes,
    PackageFileRole Role,
    string? PrerequisiteId = null,
    IReadOnlyList<string>? OriginalSha256 = null)
{
    /// <summary>
    /// Cho biết file hiện có ở đích là bản gốc của game mà package khai báo được phép thay thế.
    /// </summary>
    public bool IsOriginalFile(string? sha256) =>
        sha256 is not null
        && OriginalSha256?.Contains(sha256, StringComparer.OrdinalIgnoreCase) == true;

    public bool HasUnknownGameHash(string? sha256) =>
        OriginalSha256 is { Count: > 0 }
        && !string.IsNullOrEmpty(sha256)
        && !IsOriginalFile(sha256)
        && !string.Equals(Sha256, sha256, StringComparison.OrdinalIgnoreCase);

    public bool IsGgpkDestination()
    {
        var slash = Destination.IndexOf('/');
        return slash > 0 && Destination[..slash].EndsWith(".ggpk", StringComparison.OrdinalIgnoreCase);
    }
}
