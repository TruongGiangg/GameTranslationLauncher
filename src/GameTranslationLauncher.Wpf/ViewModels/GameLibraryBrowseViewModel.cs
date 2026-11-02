using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows.Data;
using System.Windows.Input;
using GameTranslationLauncher.Application.Catalog;
using GameTranslationLauncher.Wpf.Commands;

namespace GameTranslationLauncher.Wpf.ViewModels;

/// <summary>
/// Trạng thái duyệt kho game của thanh bên: tìm kiếm, lọc, sắp xếp, nhóm và thu gọn/mở rộng.
/// Chỉ cấu hình ICollectionView; danh sách gốc vẫn thuộc GameLibraryViewModel.
/// </summary>
public sealed class GameLibraryBrowseViewModel : ObservableObject
{
    private readonly IReadOnlyCollection<GameLibraryItemViewModel> games;
    private readonly ICollectionView view;
    private LauncherLibraryText text;
    private string query = string.Empty;
    private LibraryFilter filter = LibraryFilter.All;
    private LibrarySort sort = LibrarySort.Smart;
    private bool isExpanded;

    public GameLibraryBrowseViewModel(ObservableCollection<GameLibraryItemViewModel> games, LauncherLibraryText text)
    {
        this.games = games ?? throw new ArgumentNullException(nameof(games));
        this.text = text ?? throw new ArgumentNullException(nameof(text));
        view = CollectionViewSource.GetDefaultView(games);
        view.Filter = item => item is GameLibraryItemViewModel game && Matches(game);
        Filters = new(Enum.GetValues<LibraryFilter>().Select(key => new LibraryOptionViewModel(key, SelectFilter, showCount: true)));
        Sorts = new(Enum.GetValues<LibrarySort>().Select(key => new LibraryOptionViewModel(key, SelectSort, showCount: false)));
        ToggleExpandCommand = new RelayCommand(() => IsExpanded = !IsExpanded);
        ClearFilterCommand = new RelayCommand(() => SelectFilter(Filters[0]));
        ShowAllCommand = new RelayCommand(() => { Query = string.Empty; SelectFilter(Filters[0]); });
        games.CollectionChanged += (_, _) => Refresh();
        ApplyText(text);
        ApplySort();
    }

    public ICollectionView View => view;

    /// <summary>Raised after the visible list changed (search, filter, sort or statuses).</summary>
    public event Action? Refreshed;

    public ObservableCollection<LibraryOptionViewModel> Filters { get; }

    public ObservableCollection<LibraryOptionViewModel> Sorts { get; }

    public ICommand ToggleExpandCommand { get; }

    public ICommand ClearFilterCommand { get; }

    public ICommand ShowAllCommand { get; }

    public LauncherLibraryText Text
    {
        get => text;
        private set => SetProperty(ref text, value);
    }

    public bool IsExpanded
    {
        get => isExpanded;
        set
        {
            if (SetProperty(ref isExpanded, value))
            {
                OnPropertyChanged(nameof(Columns));
                OnPropertyChanged(nameof(ToggleTooltip));
            }
        }
    }

    public int Columns => IsExpanded ? 3 : 1;

    public string ToggleTooltip => IsExpanded ? Text.CollapseTooltip : Text.ExpandTooltip;

    public string Query
    {
        get => query;
        set
        {
            if (SetProperty(ref query, value ?? string.Empty))
            {
                Refresh();
            }
        }
    }

    public string Summary => string.Format(Text.SummaryFormat, games.Count, games.Count(game => game.HasTranslationPackage));

    public string ResultCount => string.Format(Text.ResultCountFormat, view.Cast<object>().Count());

    public bool HasResults => !view.IsEmpty;

    public bool HasActiveFilter => filter != LibraryFilter.All;

    public string ActiveFilterLabel => string.Format(Text.ActiveFilterFormat, FilterLabel(filter));

    public bool Matches(GameLibraryItemViewModel game) =>
        GameSearchMatcher.Matches(query, game.DisplayName, game.Id) && PassesFilter(game, filter);

    /// <summary>Re-applies filter/sort/groups and recounts; call after statuses change.</summary>
    public void Refresh()
    {
        view.Refresh();
        foreach (var option in Filters)
        {
            var key = (LibraryFilter)option.Key;
            option.Count = games.Count(game => GameSearchMatcher.Matches(query, game.DisplayName, game.Id) && PassesFilter(game, key));
        }

        OnPropertyChanged(nameof(Summary));
        OnPropertyChanged(nameof(ResultCount));
        OnPropertyChanged(nameof(HasResults));
        Refreshed?.Invoke();
    }

    public void ApplyText(LauncherLibraryText value)
    {
        Text = value ?? throw new ArgumentNullException(nameof(value));
        foreach (var option in Filters)
        {
            option.Label = FilterLabel((LibraryFilter)option.Key);
            option.IsSelected = (LibraryFilter)option.Key == filter;
        }

        foreach (var option in Sorts)
        {
            option.Label = (LibrarySort)option.Key switch
            {
                LibrarySort.Name => value.SortName,
                LibrarySort.Recent => value.SortRecent,
                _ => value.SortSmart
            };
            option.IsSelected = (LibrarySort)option.Key == sort;
        }

        OnPropertyChanged(nameof(ToggleTooltip));
        OnPropertyChanged(nameof(ActiveFilterLabel));
        Refresh();
    }

    private static bool PassesFilter(GameLibraryItemViewModel game, LibraryFilter key) => key switch
    {
        LibraryFilter.OnPc => game.IsOnPc,
        LibraryFilter.UpdateAvailable => game.LibraryState == LibraryState.UpdateAvailable,
        LibraryFilter.Translated => game.HasTranslationPackage,
        LibraryFilter.ComingSoon => !game.HasTranslationPackage,
        _ => true
    };

    private string FilterLabel(LibraryFilter key) => key switch
    {
        LibraryFilter.OnPc => Text.FilterOnPc,
        LibraryFilter.UpdateAvailable => Text.FilterUpdateAvailable,
        LibraryFilter.Translated => Text.FilterTranslated,
        LibraryFilter.ComingSoon => Text.FilterComingSoon,
        _ => Text.FilterAll
    };

    private void SelectFilter(LibraryOptionViewModel option)
    {
        filter = (LibraryFilter)option.Key;
        foreach (var item in Filters)
        {
            item.IsSelected = ReferenceEquals(item, option);
        }

        OnPropertyChanged(nameof(HasActiveFilter));
        OnPropertyChanged(nameof(ActiveFilterLabel));
        Refresh();
    }

    private void SelectSort(LibraryOptionViewModel option)
    {
        sort = (LibrarySort)option.Key;
        foreach (var item in Sorts)
        {
            item.IsSelected = ReferenceEquals(item, option);
        }

        ApplySort();
        Refresh();
    }

    private void ApplySort()
    {
        using (view.DeferRefresh())
        {
            view.GroupDescriptions.Clear();
            view.SortDescriptions.Clear();
            // Always grouped: the list stacks groups and each group lays its games out in 1 or 3 columns.
            // Name/Recent use one header-less group (-1).
            view.GroupDescriptions.Add(new PropertyGroupDescription(sort == LibrarySort.Smart
                ? nameof(GameLibraryItemViewModel.LibraryGroup)
                : nameof(GameLibraryItemViewModel.SingleGroup)));
            switch (sort)
            {
                case LibrarySort.Smart:
                    view.SortDescriptions.Add(new SortDescription(nameof(GameLibraryItemViewModel.LibraryGroup), ListSortDirection.Ascending));
                    view.SortDescriptions.Add(new SortDescription(nameof(GameLibraryItemViewModel.LibraryState), ListSortDirection.Ascending));
                    break;
                case LibrarySort.Recent:
                    view.SortDescriptions.Add(new SortDescription(nameof(GameLibraryItemViewModel.LastUpdatedDay), ListSortDirection.Descending));
                    break;
            }

            view.SortDescriptions.Add(new SortDescription(nameof(GameLibraryItemViewModel.DisplayName), ListSortDirection.Ascending));
        }
    }
}
