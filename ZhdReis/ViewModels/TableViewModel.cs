using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ZhdReis.Models;
using ZhdReis.Services;

namespace ZhdReis.ViewModels;

/// <summary>
/// ViewModel одной таблицы внутри раздела: загрузка строк, фильтрация поиском,
/// выделение строки, открытие окна записи (создание/редактирование/просмотр),
/// удаление выбранной записи.
/// </summary>
public partial class TableViewModel : ViewModelBase
{
    private readonly IApiClient _api;
    private readonly IDialogService _dialogs;

    private List<object> _all = new();
    private string _search = "";
    private DataSnapshot _snapshot = null!;
    private bool _loading;

    public TableViewModel(ITableDefinition definition, IApiClient api, IDialogService dialogs)
    {
        Definition = definition;
        _api = api;
        _dialogs = dialogs;
    }

    public ITableDefinition Definition { get; }

    /// <summary>Название таблицы для пилюли-переключателя.</summary>
    public string TableTitle => Definition.Title;

    /// <summary>Строки, видимые с учётом поиска.</summary>
    public IReadOnlyList<object> VisibleRows { get; private set; } = Array.Empty<object>();

    public bool HasVisibleRows => VisibleRows.Count > 0;

    /// <summary>Показывать ли «Нет записей» (не во время загрузки и без ошибки).</summary>
    public bool NoRowsVisible => !IsLoading && LoadError is null && VisibleRows.Count == 0;

    /// <summary>Текст ошибки загрузки (не null — когда сервер/БД недоступны).</summary>
    public string? LoadError { get; private set; }

    /// <summary>Снимок данных для вычисляемых колонок (обновляется при загрузке).</summary>
    public DataSnapshot? Snapshot { get; private set; }

    /// <summary>События для view-кода, который строит таблицу вручную.</summary>
    public event Action? Rebuilt;
    public event Action? SelectionChanged;

    [ObservableProperty]
    private object? _selectedEntity;

    [ObservableProperty]
    private bool _isLoading;

    partial void OnSelectedEntityChanged(object? oldValue, object? newValue)
    {
        SelectionChanged?.Invoke();
    }

    public void SetSearch(string query)
    {
        var changed = !string.Equals(_search, query, StringComparison.OrdinalIgnoreCase);
        _search = query ?? "";
        if (!changed) return;
        ApplyFilter();
        OnPropertyChanged(nameof(HasVisibleRows));
        OnPropertyChanged(nameof(NoRowsVisible));
        Rebuilt?.Invoke();
    }

    public async Task LoadAsync()
    {
        if (_loading) return;
        _loading = true;
        IsLoading = true;
        try
        {
            var snapshotTask = DataSnapshot.LoadAsync(_api);
            var rowsTask = Definition.LoadAsync(_api);
            await Task.WhenAll(snapshotTask, rowsTask);
            _snapshot = snapshotTask.Result;
            _all = rowsTask.Result.ToList();
            Snapshot = _snapshot;
            LoadError = null;
            ApplyFilter();
        }
        catch (ApiException ex)
        {
            // Сервер ответил ошибкой: показываем сообщение в карточке таблицы
            // и пишем в журнал — приложение больше не «вылетает» молча.
            _all = new List<object>();
            _snapshot = null!;
            Snapshot = null;
            VisibleRows = Array.Empty<object>();
            LoadError = ApiErrorText.Humanize(ex.Message);
            ErrorLog.Report(ex, $"Загрузка раздела «{Definition.Title}»", ErrorSeverity.Error);
        }
        catch (Exception ex)
        {
            _all = new List<object>();
            _snapshot = null!;
            Snapshot = null;
            VisibleRows = Array.Empty<object>();
            LoadError = "Не удалось связаться с сервером. Проверьте, что он запущен, и нажмите «Повторить».";
            ErrorLog.Report(ex, $"Загрузка раздела «{Definition.Title}»", ErrorSeverity.Error);
        }
        finally
        {
            _loading = false;
            IsLoading = false;
        }
        OnPropertyChanged(nameof(HasVisibleRows));
        OnPropertyChanged(nameof(NoRowsVisible));
        OnPropertyChanged(nameof(LoadError));
        Rebuilt?.Invoke();
    }

    /// <summary>Повторить загрузку (кнопка «Повторить» на экране ошибки).</summary>
    [RelayCommand]
    public Task ReloadAsync() => LoadAsync();

    private void ApplyFilter()
    {
        // _snapshot может быть null, если данные ещё не загрузились или загрузка
        // упала — раньше поиск в этот момент ронял приложение (NullReferenceException
        // в вычисляемых колонках), теперь просто ждём данных.
        if (string.IsNullOrWhiteSpace(_search) || _snapshot is null)
        {
            VisibleRows = _all;
            return;
        }
        VisibleRows = _all
            .Where(row => Definition.Columns.Any(c => c.SearchText(row, _snapshot)
                .Contains(_search, StringComparison.OrdinalIgnoreCase)))
            .ToList();
    }

    /// <summary>Клик по строке — выделение.</summary>
    public void Select(object? entity)
    {
        SelectedEntity = entity;
    }

    /// <summary>Двойной клик по строке — редактирование или просмотр (для read-only).</summary>
    [RelayCommand]
    private async Task RowActivatedAsync(object? row)
    {
        if (row is null) return;
        var mode = Definition.IsReadOnly ? EditorMode.View : EditorMode.Edit;
        await OpenEditorAsync(row, mode);
    }

    public async Task OpenCreateAsync()
    {
        if (Definition.IsReadOnly) return;
        await OpenEditorAsync(Definition.CreateNew(), EditorMode.Create);
    }

    private async Task OpenEditorAsync(object entity, EditorMode mode)
    {
        try
        {
            var result = await _dialogs.ShowEditorAsync(Definition, entity, mode);
            if (result)
            {
                SelectedEntity = null;
                await LoadAsync(); // перечитываем данные, как настоящий клиент
            }
        }
        catch (Exception ex)
        {
            // открытие окна строит снимок данных — при недоступном сервере раньше
            // приложение падало; теперь ошибка уходит в журнал
            ErrorLog.Report(ex, $"Открытие окна «{Definition.Singular}»", ErrorSeverity.Error);
        }
    }

    public async Task DeleteSelectedAsync()
    {
        if (Definition.IsReadOnly || SelectedEntity is null) return;
        var ok = await _dialogs.ConfirmDeleteAsync(Definition.Describe(SelectedEntity));
        if (!ok) return;
        try
        {
            await Definition.DeleteAsync(_api, SelectedEntity);
        }
        catch (ApiException ex)
        {
            // Обычная ситуация: запись связана с другими (ON DELETE RESTRICT).
            // Текст от PostgreSQL уходит в журнал, приложение продолжает работать.
            ErrorLog.Report(new Exception(ApiErrorText.Humanize(ex.Message)) { Source = ex.Message },
                $"Удаление: {Definition.Describe(SelectedEntity)}", ErrorSeverity.Error);
            SelectedEntity = null;
            return;
        }
        catch (Exception ex)
        {
            ErrorLog.Report(ex, $"Удаление: {Definition.Describe(SelectedEntity)}", ErrorSeverity.Error);
            SelectedEntity = null;
            return;
        }
        SelectedEntity = null;
        await LoadAsync();
    }
}
