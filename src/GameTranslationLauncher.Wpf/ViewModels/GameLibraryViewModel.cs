using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows.Input;
using System.Windows.Data;
using GameTranslationLauncher.Application.Catalog;
using GameTranslationLauncher.Wpf.Commands;
using GameTranslationLauncher.Wpf.Services;

namespace GameTranslationLauncher.Wpf.ViewModels;

/// <summary>
/// Tải catalog local và điều phối selection giữa navigation sidebar và detail panel.
/// </summary>
public sealed class GameLibraryViewModel : ObservableObject
{
    private readonly LoadGameCatalogUseCase loadCatalogUseCase;
    private readonly CheckGameStatusUseCase checkGameStatusUseCase;
    private readonly GameArtworkResolver artworkResolver;
    private readonly GamePresentationResolver presentationResolver;
    private readonly GameOperationViewModel operations;
    private readonly LauncherSettingsViewModel settings;
    private readonly UpdateViewModel update;
    private GameLibraryItemViewModel? selectedGame;
    private int catalogGeneration;
    private bool isLoading;
    private bool isSettingsVisible;
    private bool isInfoVisible;
    private int catalogGameCount;
    private int catalogErrorCount;
    private bool catalogLoadFailed;
    private bool hasLoadedCatalog;
    private string catalogMessage = string.Empty;

    public GameLibraryViewModel(
        LoadGameCatalogUseCase loadCatalogUseCase,
        CheckGameStatusUseCase checkGameStatusUseCase,
        GameArtworkResolver artworkResolver,
        GamePresentationResolver presentationResolver,
        GameOperationViewModel operations,
        LauncherSettingsViewModel settings,
        UpdateViewModel update)
    {
        this.loadCatalogUseCase = loadCatalogUseCase ?? throw new ArgumentNullException(nameof(loadCatalogUseCase));
        this.checkGameStatusUseCase = checkGameStatusUseCase ?? throw new ArgumentNullException(nameof(checkGameStatusUseCase));
        this.artworkResolver = artworkResolver ?? throw new ArgumentNullException(nameof(artworkResolver));
        this.presentationResolver = presentationResolver ?? throw new ArgumentNullException(nameof(presentationResolver));
        this.operations = operations ?? throw new ArgumentNullException(nameof(operations));
        this.settings = settings ?? throw new ArgumentNullException(nameof(settings));
        this.update = update ?? throw new ArgumentNullException(nameof(update));
        Details = new GameDetailsViewModel();
        Browse = new GameLibraryBrowseViewModel(Games, this.settings.Text.Application.Library);
        Browse.Refreshed += KeepSelectionVisible;
        this.operations.CatalogRefreshRequested += LoadAsync;
        this.operations.StatusCheckRequested += CheckStatusAsync;
        this.settings.PresentationChanged += ApplyPresentationText;
        ApplyPresentationText(this.settings.Text);
        RefreshCatalogCommand = new AsyncRelayCommand(LoadAsync, () => !IsLoading);
        ShowSettingsCommand = new RelayCommand(ShowSettings);
        HideSettingsCommand = new RelayCommand(HideSettings);
        ShowInfoCommand = new RelayCommand(() => { IsSettingsVisible = false; IsInfoVisible = true; });
        HideInfoCommand = new RelayCommand(() => IsInfoVisible = false);
    }

    public ObservableCollection<GameLibraryItemViewModel> Games { get; } = [];

    /// <summary>
    /// View của sidebar (tìm, lọc, sắp xếp, nhóm); danh sách gốc vẫn là nguồn catalog duy nhất.
    /// </summary>
    public ICollectionView FilteredGames => Browse.View;

    public GameLibraryBrowseViewModel Browse { get; }

    public GameDetailsViewModel Details { get; }

    public string GameSearchQuery
    {
        get => Browse.Query;
        set
        {
            if (Browse.Query != (value ?? string.Empty))
            {
                Browse.Query = value ?? string.Empty;
                OnPropertyChanged();
            }
        }
    }

    public string SearchGamesPlaceholder => settings.Text.Application.SearchGamesPlaceholder;

    public GameOperationViewModel Operations => operations;

    public LauncherSettingsViewModel Settings => settings;

    public UpdateViewModel Update => update;

    public ICommand RefreshCatalogCommand { get; }

    public ICommand ShowSettingsCommand { get; }

    public ICommand HideSettingsCommand { get; }

    public ICommand ShowInfoCommand { get; }

    public ICommand HideInfoCommand { get; }

    public bool IsInfoVisible
    {
        get => isInfoVisible;
        private set => SetProperty(ref isInfoVisible, value);
    }

    public bool IsSettingsVisible
    {
        get => isSettingsVisible;
        private set => SetProperty(ref isSettingsVisible, value);
    }

    public GameLibraryItemViewModel? SelectedGame
    {
        get => selectedGame;
        set
        {
            // The ListBox pushes null when a filter hides the selected game; keep showing a game instead of
            // an empty details screen (KeepSelectionVisible then moves to the first visible one).
            if (value is null && Games.Count > 0)
            {
                return;
            }

            if (!SetProperty(ref selectedGame, value))
            {
                return;
            }

            Details.Show(value);
            Operations.SelectGame(value);
        }
    }

    public bool IsLoading
    {
        get => isLoading;
        private set
        {
            if (!SetProperty(ref isLoading, value))
            {
                return;
            }

            ((AsyncRelayCommand)RefreshCatalogCommand).RaiseCanExecuteChanged();
        }
    }

    public string CatalogMessage
    {
        get => catalogMessage;
        private set => SetProperty(ref catalogMessage, value);
    }

    public bool HasCatalogWarning => catalogLoadFailed || catalogErrorCount > 0;

    public async Task LoadAsync()
    {
        var generation = ++catalogGeneration;
        IsLoading = true;
        try
        {
            var previousGameId = SelectedGame?.Id ?? settings.LastSelectedGameId;
            var result = await loadCatalogUseCase.ExecuteAsync();
            ReplaceGames(result.Items);
            SelectedGame = Games.FirstOrDefault(game => string.Equals(
                game.Id,
                previousGameId,
                StringComparison.OrdinalIgnoreCase)) ?? Games.FirstOrDefault();
            catalogGameCount = result.Items.Count;
            catalogErrorCount = result.Errors.Count;
            hasLoadedCatalog = true;
            catalogLoadFailed = false;
            UpdateCatalogMessage();
            _ = RefreshInstalledStatusesAsync();
            _ = RefreshPackagesAsync(result, generation);
        }
        catch (Exception)
        {
            Games.Clear();
            SelectedGame = null;
            catalogGameCount = 0;
            catalogErrorCount = 0;
            hasLoadedCatalog = true;
            catalogLoadFailed = true;
            UpdateCatalogMessage();
        }
        finally
        {
            IsLoading = false;
        }
    }

    private async Task RefreshPackagesAsync(GameCatalogResult local, int generation)
    {
        var result = await loadCatalogUseCase.CheckForUpdatesAsync(local);
        if (result is null || generation != catalogGeneration)
        {
            return;
        }

        var changes = new List<GameCatalogItem>();
        foreach (var item in result.Items.Where(item => item.AvailablePackage.Remote is not null))
        {
            try
            {
                changes.Add(item.GameRoot is null ? item : await checkGameStatusUseCase.ExecuteAsync(item));
            }
            catch (Exception)
            {
                // Keep the existing item when its installation cannot be checked.
            }
        }

        if (changes.Count == 0 || generation != catalogGeneration
            || operations.IsOperationInProgress || operations.IsConfirmationVisible)
        {
            return;
        }

        foreach (var item in changes)
        {
            var id = item.AvailablePackage.Package.GameId;
            var game = new GameLibraryItemViewModel(item, artworkResolver.Resolve(id), presentationResolver.Resolve(id));
            var previous = Games.FirstOrDefault(candidate => candidate.Id == id);
            if (previous is null)
            {
                Games.Add(game);
            }
            else
            {
                var selected = previous == SelectedGame;
                Games[Games.IndexOf(previous)] = game;
                if (selected)
                {
                    SelectedGame = game;
                }
            }
        }

        SelectedGame ??= Games.FirstOrDefault();
        catalogGameCount = Games.Count(game => game.HasTranslationPackage);
        settings.SetAvailableGames(Games.Select(game => new ReportGameOption(game.Id, game.DisplayName)));
        UpdateCatalogMessage();
        Browse.Refresh();
    }

    public Task InitializeAsync() => settings.InitializeAsync();

    /// <summary>
    /// Kiểm tra cập nhật Launcher trên GitHub Releases. Lỗi mạng bị nuốt trong use case,
    /// nên gọi song song với LoadAsync không làm chậm hay làm hỏng lần khởi động không mạng.
    /// </summary>
    public Task CheckForUpdatesAsync() => update.CheckForUpdateAsync();

    private async Task CheckStatusAsync(GameLibraryItemViewModel game)
    {
        if (game.CatalogItem is not { } catalogItem)
        {
            return;
        }

        var updatedItem = await checkGameStatusUseCase.ExecuteAsync(catalogItem);
        game.UpdateCatalogItem(updatedItem);
        Browse.Refresh();

        if (ReferenceEquals(SelectedGame, game))
        {
            Details.Show(game);
            Operations.RefreshSelectedGame();
        }
    }

    /// <summary>
    /// Kiểm tra (chỉ đọc) trạng thái các game đã chọn thư mục, để bộ lọc "Có cập nhật"/nhóm "Trên máy" đúng
    /// ngay khi mở Launcher. Chạy sau khi catalog đã hiện nên không làm chậm khởi động.
    /// </summary>
    private async Task RefreshInstalledStatusesAsync()
    {
        foreach (var game in Games.Where(game => game.CatalogItem?.GameRoot is not null).ToArray())
        {
            try
            {
                game.UpdateCatalogItem(await checkGameStatusUseCase.ExecuteAsync(game.CatalogItem!));
            }
            catch (Exception)
            {
                // NOTE: a failed background check keeps the "not checked" state; the user can still check manually.
            }
        }

        Browse.Refresh();
        if (SelectedGame is { } selected)
        {
            Details.Show(selected);
            Operations.RefreshSelectedGame();
        }
    }

    private void ReplaceGames(IReadOnlyList<GameCatalogItem> items)
    {
        Games.Clear();
        foreach (var item in items)
        {
            var gameId = item.AvailablePackage.Package.GameId;
            Games.Add(new GameLibraryItemViewModel(
                item,
                artworkResolver.Resolve(gameId),
                presentationResolver.Resolve(gameId)));
        }

        var packagedGameIds = items
            .Select(item => item.AvailablePackage.Package.GameId)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var definition in presentationResolver.GetUntranslatedGames()
                     .Where(definition => !packagedGameIds.Contains(definition.GameId)))
        {
            Games.Add(new GameLibraryItemViewModel(
                definition,
                artworkResolver.Resolve(definition.GameId)));
        }

        settings.SetAvailableGames(Games.Select(game => new ReportGameOption(game.Id, game.DisplayName)));
    }

    private void KeepSelectionVisible()
    {
        if (selectedGame is not null && Browse.Matches(selectedGame))
        {
            return;
        }

        // Empty result: keep the current game on screen until the filter changes again.
        if (Browse.View.Cast<GameLibraryItemViewModel>().FirstOrDefault() is { } first)
        {
            SelectedGame = first;
        }
    }

    private void ShowSettings() { IsInfoVisible = false; IsSettingsVisible = true; }

    private void HideSettings() => IsSettingsVisible = false;

    private void ApplyPresentationText(LauncherSettingsText value)
    {
        Details.ApplyText(value.Application);
        operations.ApplyText(value.Operation);
        update.ApplyText(value.Update);
        Browse.ApplyText(value.Application.Library);
        OnPropertyChanged(nameof(SearchGamesPlaceholder));
        UpdateCatalogMessage();
    }

    private void UpdateCatalogMessage()
    {
        OnPropertyChanged(nameof(HasCatalogWarning));
        if (catalogLoadFailed)
        {
            CatalogMessage = settings.Text.Application.CatalogLoadFailed;
            return;
        }

        // Skipped packages are reported even when no valid package remains.
        CatalogMessage = !hasLoadedCatalog
            ? settings.Text.Application.CatalogLoading
            : catalogErrorCount > 0
                ? string.Format(settings.Text.Application.CatalogLoadedWithErrorsFormat, catalogGameCount, catalogErrorCount)
            : catalogGameCount == 0
                ? settings.Text.Application.CatalogEmpty
                : string.Format(settings.Text.Application.CatalogLoadedFormat, catalogGameCount);
    }
}
