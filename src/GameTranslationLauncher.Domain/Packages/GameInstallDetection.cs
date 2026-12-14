namespace GameTranslationLauncher.Domain.Packages;

/// <summary>
/// Các marker và process dùng để xác minh game trước khi thay đổi file.
/// </summary>
public sealed record GameInstallDetection(
    IReadOnlyList<GameDetectionMarker> RequiredPaths,
    IReadOnlyList<string> BlockedProcessNames)
{
    /// <summary>Other marker sets for the same game (e.g. Steam build); matching any one full set is enough.</summary>
    public IReadOnlyList<IReadOnlyList<GameDetectionMarker>> AlternativeRequiredPaths { get; init; } = [];

    public IEnumerable<IReadOnlyList<GameDetectionMarker>> MarkerSets => [RequiredPaths, .. AlternativeRequiredPaths];
}
