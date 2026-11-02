namespace GameTranslationLauncher.Wpf.ViewModels;

/// <summary>
/// Trạng thái của một game trong thanh danh sách, dùng để lọc, nhóm và tô chấm màu.
/// Thứ tự enum cũng là thứ tự ưu tiên khi sắp xếp "Đề xuất".
/// </summary>
public enum LibraryState
{
    Installed,
    UpdateAvailable,
    OnPc,
    Available,
    ComingSoon
}

/// <summary>Bộ lọc nhanh của thanh danh sách khi mở rộng.</summary>
public enum LibraryFilter
{
    All,
    OnPc,
    UpdateAvailable,
    Translated,
    ComingSoon
}

/// <summary>Kiểu sắp xếp của thanh danh sách khi mở rộng.</summary>
public enum LibrarySort
{
    Smart,
    Name,
    Recent
}
