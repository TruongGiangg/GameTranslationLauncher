using System.Windows.Input;
using GameTranslationLauncher.Wpf.Commands;

namespace GameTranslationLauncher.Wpf.ViewModels;

/// <summary>
/// Một chip lọc hoặc một nút sắp xếp trong thanh danh sách mở rộng.
/// </summary>
public sealed class LibraryOptionViewModel : ObservableObject
{
    private string label = string.Empty;
    private int count;
    private bool isSelected;

    public LibraryOptionViewModel(object key, Action<LibraryOptionViewModel> select, bool showCount)
    {
        Key = key;
        ShowCount = showCount;
        SelectCommand = new RelayCommand(() => select(this), () => IsEnabled);
    }

    public object Key { get; }

    public bool ShowCount { get; }

    public ICommand SelectCommand { get; }

    public string Label
    {
        get => label;
        set => SetProperty(ref label, value);
    }

    public int Count
    {
        get => count;
        set
        {
            if (SetProperty(ref count, value))
            {
                OnPropertyChanged(nameof(IsEnabled));
                ((RelayCommand)SelectCommand).RaiseCanExecuteChanged();
            }
        }
    }

    // A filter with no matching game cannot be picked (except "All").
    public bool IsEnabled => !ShowCount || Count > 0 || Key is LibraryFilter.All;

    public bool IsSelected
    {
        get => isSelected;
        set => SetProperty(ref isSelected, value);
    }
}
