using GameTranslationLauncher.Infrastructure.FileSystem;

namespace GameTranslationLauncher.Infrastructure.Ggpk;

/// <summary>
/// Destination dạng <c>Content.ggpk/data/...</c>: segment đầu là file container trong game root,
/// phần còn lại là đường dẫn bên trong container.
/// </summary>
internal sealed record GgpkContainerPath(string ContainerFile, string InnerPath)
{
    private const string BundlesIndexPath = "Bundles2/_.index.bin";

    public static bool IsContainerPath(string destination)
    {
        var slash = destination.IndexOf('/');
        return slash > 0 && destination[..slash].EndsWith(".ggpk", StringComparison.OrdinalIgnoreCase);
    }

    public static GgpkContainerPath Parse(string gameRoot, string destination)
    {
        if (!IsContainerPath(destination))
        {
            throw new ArgumentException("Destination không trỏ vào ggpk.", nameof(destination));
        }

        var slash = destination.IndexOf('/');
        var container = SafeGamePathResolver.Resolve(gameRoot, destination[..slash]);
        // Steam/Epic builds have no Content.ggpk: the same files live in Bundles2 behind _.index.bin.
        var bundlesIndex = SafeGamePathResolver.Resolve(gameRoot, BundlesIndexPath);
        if (!File.Exists(container) && File.Exists(bundlesIndex))
        {
            container = bundlesIndex;
        }

        return new GgpkContainerPath(container, destination[(slash + 1)..].ToLowerInvariant());
    }

    /// <summary>Thư mục cha, tối đa 3 segment: đủ hẹp để hash nhanh, đủ rộng để gom nhiều file một lần.</summary>
    public string HashPrefix
    {
        get
        {
            var segments = InnerPath.Split('/');
            return string.Join('/', segments.Take(Math.Min(3, segments.Length - 1))) + "/";
        }
    }
}
