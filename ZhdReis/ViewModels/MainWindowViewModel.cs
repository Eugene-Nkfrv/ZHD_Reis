using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ZhdReis.Models;
using ZhdReis.Services;

namespace ZhdReis.ViewModels;

/// <summary>Пункт бокового меню.</summary>
public sealed record NavItem(string Title, string IconPath, ViewModelBase Page);

/// <summary>
/// Корневая ViewModel: навигация по разделам в рамках одного окна
/// (UserControl-страницы подставляются в область контента) и глобальный поиск.
/// Профиль в шапке — данные вошедшего пользователя (из таблицы "user" в БД).
/// Колокольчик в шапке — журнал ошибок: сколько ошибок ещё не просмотрено.
/// </summary>
public partial class MainWindowViewModel : ViewModelBase
{
    public const string AppTitle = "ЖДРейс";
    public const string AppSubtitle = "АИС планирования перевозок";

    private readonly IApiClient _api;
    private readonly IDialogService _dialogs;

    /// <summary>Кто вошёл в систему (результат POST /api/auth/login).</summary>
    public LoginResult CurrentUser { get; }

    /// <summary>Имя для профиля в шапке — логин вошедшего.</summary>
    public string ProfileName => CurrentUser.Login;

    /// <summary>Роль для профиля: «Планировщик» или «Диспетчер».</summary>
    public string ProfileRole => CurrentUser.RoleName;

    /// <summary>Инициалы из логина (до двух символов).</summary>
    public string ProfileInitials => new string(
        CurrentUser.Login.Take(2).Select(char.ToUpperInvariant).ToArray());

    [ObservableProperty]
    private string _searchText = "";

    [ObservableProperty]
    private ViewModelBase? _currentPage;

    [ObservableProperty]
    private int _selectedNavIndex = -1;

    /// <summary>Сколько ошибок ждут просмотра (значок на колокольчике).</summary>
    [ObservableProperty]
    private int _errorBadgeCount;

    /// <summary>Показывать ли значок с числом новых ошибок.</summary>
    public bool ErrorBadgeVisible => ErrorBadgeCount > 0;

    public IReadOnlyList<NavItem> NavItems { get; }

    public MainWindowViewModel(IApiClient api, IDialogService dialogs, LoginResult currentUser)
    {
        _api = api;
        _dialogs = dialogs;
        CurrentUser = currentUser;

        var items = new List<NavItem>
        {
            new("Карта сети", Icons.Map, new MapViewModel(api)),
        };
        foreach (var section in Schema.BuildSections(ProfileRole.Trim().ToLower()))
        {
            items.Add(new NavItem(section.Title, section.IconPath, new EntitySectionViewModel(section, api, dialogs)));
        }
        NavItems = items;

        ErrorLog.Changed += OnErrorLogChanged;
        RefreshErrorBadge();

        SelectedNavIndex = 0; // открываем «Карта сети»
    }

    private void OnErrorLogChanged()
    {
        RefreshErrorBadge();
    }

    private void RefreshErrorBadge()
    {
        ErrorBadgeCount = ErrorLog.NewCount;
        OnPropertyChanged(nameof(ErrorBadgeVisible));
    }

    /// <summary>Открыть единый журнал ошибок.</summary>
    [RelayCommand]
    public void ShowErrorLog()
    {
        ErrorLog.MarkSeen();
        RefreshErrorBadge();
        Views.ErrorLogWindow.ShowOrActivate();
    }

    partial void OnSelectedNavIndexChanged(int value)
    {
        if (value < 0 || value >= NavItems.Count) return;
        CurrentPage = NavItems[value].Page;
    }

    partial void OnCurrentPageChanged(ViewModelBase? oldValue, ViewModelBase? newValue)
    {
        // Новая страница получает текущее поисковое слово, чтобы фильтр не сбрасывался.
        if (newValue is ISearchAware aware)
            aware.ApplySearch(SearchText);
    }

    partial void OnSearchTextChanged(string value)
    {
        if (CurrentPage is ISearchAware aware)
            aware.ApplySearch(value);
    }
}
