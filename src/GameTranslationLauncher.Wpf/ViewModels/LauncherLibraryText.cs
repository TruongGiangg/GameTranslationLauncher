namespace GameTranslationLauncher.Wpf.ViewModels;

/// <summary>
/// Chuỗi của thanh danh sách game (thu gọn/mở rộng, lọc, sắp xếp, nhóm).
/// </summary>
public sealed record LauncherLibraryText(
    string Title,
    string SummaryFormat,
    string ResultCountFormat,
    string ExpandTooltip,
    string CollapseTooltip,
    string FilterAll,
    string FilterOnPc,
    string FilterUpdateAvailable,
    string FilterTranslated,
    string FilterComingSoon,
    string SortSmart,
    string SortName,
    string SortRecent,
    string GroupOnPc,
    string GroupAvailable,
    string GroupComingSoon,
    string ActiveFilterFormat,
    string NoResults,
    string ShowAll);
