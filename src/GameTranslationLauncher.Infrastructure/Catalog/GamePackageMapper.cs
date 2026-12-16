using System.Globalization;
using GameTranslationLauncher.Domain.Packages;
using GameTranslationLauncher.Infrastructure.Catalog.Serialization;

namespace GameTranslationLauncher.Infrastructure.Catalog;

internal static class GamePackageMapper
{
    public static GamePackage Map(GamePackageDocument document)
    {
        var payloadFiles = document.PayloadFiles
            .Select(file => new GamePackageFile(
                file.Source,
                file.Destination,
                file.Sha256,
                file.SizeBytes,
                MapRole(file.Role),
                OriginalSha256: file.OriginalSha256?.ToArray()))
            .ToArray();

        var prerequisites = document.Prerequisites
            .Select(prerequisite => new GamePrerequisite(
                prerequisite.Id,
                prerequisite.DisplayName,
                prerequisite.Description,
                prerequisite.RequiresExplicitConsent,
                prerequisite.Files
                    .Select(file => new GamePackageFile(
                        file.Source,
                        file.Destination,
                        file.Sha256,
                        file.SizeBytes,
                        PackageFileRole.Prerequisite,
                        prerequisite.Id))
                    .ToArray()))
            .ToArray();

        var detection = new GameInstallDetection(
            MapMarkers(document.InstallDetection.RequiredPaths),
            document.InstallDetection.BlockedProcessNames.ToArray())
        {
            AlternativeRequiredPaths = (document.InstallDetection.AlternativeRequiredPaths ?? [])
                .Select(MapMarkers)
                .ToArray()
        };
        detection = WithPathOfExile2EpicBuild(document.GameId, detection);

        return new GamePackage(
            document.SchemaVersion,
            document.GameId,
            document.DisplayName,
            document.PackageVersion,
            document.TargetLanguage,
            DateOnly.ParseExact(
                document.LastVerifiedWorkingInGame,
                "yyyy-MM-dd",
                CultureInfo.InvariantCulture),
            detection,
            payloadFiles,
            prerequisites);
    }

    // shortcut: PoE2 packages <= 1.1.1 declare no Epic build; remove once the package ships its own Epic marker set.
    private static GameInstallDetection WithPathOfExile2EpicBuild(string gameId, GameInstallDetection detection)
    {
        const string epicExe = "PathOfExileEGS.exe";
        if (gameId != "path-of-exile-2"
            || detection.MarkerSets.Any(set => set.Any(marker => marker.Path == epicExe)))
        {
            return detection;
        }

        GameDetectionMarker[] epicSet =
        [
            new(epicExe, GameDetectionMarkerKind.File),
            new("Bundles2/_.index.bin", GameDetectionMarkerKind.File)
        ];
        return new GameInstallDetection(
            detection.RequiredPaths,
            [.. detection.BlockedProcessNames, "PathOfExileEGS", "PathOfExile_x64EGS"])
        {
            AlternativeRequiredPaths = [.. detection.AlternativeRequiredPaths, epicSet]
        };
    }

    private static PackageFileRole MapRole(string role)
    {
        return role switch
        {
            "translation" => PackageFileRole.Translation,
            "companion" => PackageFileRole.Companion,
            _ => throw new InvalidOperationException($"Payload role '{role}' chưa được kiểm tra.")
        };
    }

    private static GameDetectionMarker[] MapMarkers(List<DetectionMarkerDocument> markers) =>
        markers.Select(marker => new GameDetectionMarker(marker.Path, MapMarkerKind(marker.Kind))).ToArray();

    private static GameDetectionMarkerKind MapMarkerKind(string kind)
    {
        return kind switch
        {
            "file" => GameDetectionMarkerKind.File,
            "directory" => GameDetectionMarkerKind.Directory,
            _ => throw new InvalidOperationException($"Marker kind '{kind}' chưa được kiểm tra.")
        };
    }
}
