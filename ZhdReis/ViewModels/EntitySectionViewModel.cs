using System.Collections.Generic;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ZhdReis.Models;
using ZhdReis.Services;

namespace ZhdReis.ViewModels;

/// <summary>
/// ViewModel раздела бокового меню: заголовок, пилюли-переключатели между
/// таблицами раздела (как «Станции / Депо»), кнопки «Добавить» и «Удалить».
/// Разделы, помеченные как read-only, не показывают кнопки создания и удаления,
/// а двойной клик открывает окно только для просмотра.
/// </summary>
public partial class EntitySectionViewModel : ViewModelBase, ISearchAware
{
    private readonly IApiClient _api;

    public EntitySectionViewModel(SectionDefinition section, IApiClient api, IDialogService dialogs)
    {
        _api = api;
        Title = section.Title;
        Tables = new List<TableViewModel>();
        foreach (var table in section.Tables)
        {
            var vm = new TableViewModel(table, api, dialogs);
            vm.SelectionChanged += () =>
            {
                if (ReferenceEquals(SelectedTable, vm))
                {
                    HasSelection = vm.SelectedEntity != null;
                    OnPropertyChanged(nameof(DeleteVisible));
                    DeleteCommand.NotifyCanExecuteChanged();
                }
            };
            ((List<TableViewModel>)Tables).Add(vm);
        }
        SelectedTable = Tables[0];
    }

    public string Title { get; }

    public IReadOnlyList<TableViewModel> Tables { get; }

    public bool HasTabs => Tables.Count > 1;

    [ObservableProperty]
    private TableViewModel _selectedTable = null!;

    [ObservableProperty]
    private bool _hasSelection;

    /// <summary>Заголовок кнопки «+ Добавить станцию» и т.п.</summary>
    [ObservableProperty]
    private string _addButtonTitle = "";

    public bool IsReadOnly => SelectedTable.Definition.IsReadOnly;

    /// <summary>Кнопку «Удалить» показываем только при выделенной строке в редактируемом разделе.</summary>
    public bool DeleteVisible => HasSelection && !IsReadOnly;

    public string TableTitle => SelectedTable.Definition.Title;

    partial void OnSelectedTableChanged(TableViewModel? oldValue, TableViewModel newValue)
    {
        if (newValue is null) return;
        if (oldValue is not null)
            oldValue.SetSearch(""); // у каждой таблицы — свой фильтр

        AddButtonTitle = $"+ Добавить {newValue.Definition.AddWord}";
        OnPropertyChanged(nameof(IsReadOnly));
        OnPropertyChanged(nameof(TableTitle));
        OnPropertyChanged(nameof(DeleteVisible));
        HasSelection = newValue.SelectedEntity != null;
        AddCommand.NotifyCanExecuteChanged();
        DeleteCommand.NotifyCanExecuteChanged();
        _ = newValue.LoadAsync(); // подгрузка данных при переключении пилюли (fire-and-forget)
    }

    public async Task OnNavigatedAsync()
    {
        if (SelectedTable is { } table)
            await table.LoadAsync();
    }

    public bool CanAdd() => !IsReadOnly;

    [RelayCommand(CanExecute = nameof(CanAdd))]
    private async Task AddAsync()
    {
        try
        {
            await SelectedTable.OpenCreateAsync();
        }
        finally
        {
            AddCommand.NotifyCanExecuteChanged();
            DeleteCommand.NotifyCanExecuteChanged();
        }
    }

    private bool CanDelete() => HasSelection && !IsReadOnly;

    [RelayCommand(CanExecute = nameof(CanDelete))]
    private async Task DeleteAsync()
    {
        await SelectedTable.DeleteSelectedAsync();
        HasSelection = SelectedTable.SelectedEntity != null;
        DeleteCommand.NotifyCanExecuteChanged();
    }

    public void ApplySearch(string query)
    {
        SelectedTable.SetSearch(query);
    }
}
