using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ZhdReis.Models;
using ZhdReis.Services;

namespace ZhdReis.ViewModels;

// ============================================================================
// Универсальное окно записи: создание, редактирование, просмотр.
// Поля формы описаны в Schema.cs (IFieldView) и порождают подходящие
// редакторы значений ниже. В режиме просмотра поля заблокированы.
// ============================================================================

public abstract partial class FieldEditorViewModel : ViewModelBase
{
    protected FieldEditorViewModel(IFieldView field, bool isViewMode)
    {
        Field = field;
        Label = field.Label;
        Hint = field.Hint;
        IsViewMode = isViewMode;
    }

    protected IFieldView Field { get; }

    public string Label { get; }
    public string? Hint { get; }
    public bool IsViewMode { get; }

    [ObservableProperty]
    private string? _error;

    public abstract bool Validate();

    /// <summary>Записать значение в сущность (через метаданные поля).</summary>
    public void Apply(object entity) => Field.SetValue(entity, RawValue);

    protected abstract object? RawValue { get; }
}

public sealed partial class TextFieldEditorViewModel : FieldEditorViewModel
{
    public TextFieldEditorViewModel(IFieldView field, string initial, bool isViewMode, bool multiline)
        : base(field, isViewMode)
    {
        _value = initial;
        IsMultiline = multiline;
    }

    public bool IsMultiline { get; }

    [ObservableProperty]
    private string _value = "";

    public int MaxLength => Field.MaxLength ?? int.MaxValue;
    public bool Required => Field.Required;

    protected override object? RawValue => Value;

    public override bool Validate()
    {
        Error = null;
        if (string.IsNullOrWhiteSpace(Value))
        {
            if (Field.Required) Error = "Обязательное поле";
        }
        else if (Value.Length > (Field.MaxLength ?? int.MaxValue))
        {
            Error = $"Не более {Field.MaxLength} символов";
        }
        return Error is null;
    }
}

public sealed partial class NumberFieldEditorViewModel : FieldEditorViewModel
{
    public NumberFieldEditorViewModel(IFieldView field, string initial, bool isViewMode, bool isFloat)
        : base(field, isViewMode)
    {
        _value = initial;
        IsFloat = isFloat;
    }

    public bool IsFloat { get; }

    /// <summary>Границы значений (для подсказок и тестов).</summary>
    public double Min => Field.Min;
    public double Max => Field.Max;

    [ObservableProperty]
    private string _value = "";

    private object? _rawValue;

    protected override object? RawValue => _rawValue;

    public override bool Validate()
    {
        Error = null;
        _rawValue = null;
        var text = Value?.Trim().Replace(',', '.') ?? "";
        if (text.Length == 0)
        {
            if (Field.Required) Error = "Обязательное поле";
            return Error is null;
        }

        if (IsFloat)
        {
            if (!double.TryParse(text, System.Globalization.CultureInfo.InvariantCulture, out var d))
            {
                Error = "Введите число";
            }
            else if (d < Field.Min || d > Field.Max)
            {
                Error = $"Значение должно быть от {Field.Min} до {Field.Max}";
            }
            else
            {
                _rawValue = d;
            }
        }
        else
        {
            if (!long.TryParse(text, out var i))
            {
                Error = "Введите целое число";
            }
            else if (i < (long)Field.Min || i > (long)Field.Max)
            {
                Error = $"Значение должно быть от {(long)Field.Min} до {(long)Field.Max}";
            }
            else
            {
                _rawValue = i;
            }
        }
        return Error is null;
    }
}

public sealed partial class BoolFieldEditorViewModel : FieldEditorViewModel
{
    public BoolFieldEditorViewModel(IFieldView field, bool initial, bool isViewMode)
        : base(field, isViewMode)
    {
        _selectedIndex = initial ? 1 : 0;
    }

    public IReadOnlyList<string> Options { get; } = new[] { "Нет", "Да" };

    [ObservableProperty]
    private int _selectedIndex;

    protected override object? RawValue => SelectedIndex == 1;

    public override bool Validate() { Error = null; return true; }
}

public sealed partial class ComboFieldEditorViewModel : FieldEditorViewModel
{
    public ComboFieldEditorViewModel(IFieldView field, IReadOnlyList<ComboItem> items, ComboItem? initial,
        bool isViewMode, bool isLocked)
        : base(field, isViewMode)
    {
        Items = items;
        _selected = initial;
        IsLocked = isLocked;
    }

    public IReadOnlyList<ComboItem> Items { get; }

    /// <summary>Поле заблокировано бизнес-правилом (например, роль при редактировании
    /// пользователя: триггер БД запрещает её менять — форма не даст ввести нерабочее значение).</summary>
    public bool IsLocked { get; }

    /// <summary>Итоговая доступность поля для XAML: не просмотр и не заблокировано.</summary>
    public bool IsEnabled => !IsViewMode && !IsLocked;

    [ObservableProperty]
    private ComboItem? _selected;

    public bool Required => Field.Required;

    public new string? Hint => Field.Hint;

    protected override object? RawValue => Selected;

    public override bool Validate()
    {
        // заблокированное поле всегда валидно: в нём исходное значение записи
        Error = !IsLocked && Selected is null && Field.Required ? "Выберите значение" : null;
        return Error is null;
    }
}

/// <summary>Поле пароля: маскированный ввод, обязателен при создании,
/// при редактировании пустое значение = «не менять пароль».</summary>
public sealed partial class PasswordFieldEditorViewModel : FieldEditorViewModel
{
    private readonly bool _required;
    private readonly bool _isEdit;

    public PasswordFieldEditorViewModel(IFieldView field, bool isViewMode, bool isCreate)
        : base(field, isViewMode)
    {
        _required = field.Required;
        _isEdit = !isCreate && !isViewMode;
    }

    /// <summary>Подсказка зависит от режима: при редактировании поясняем,
    //  что пустое поле означает «не менять пароль».</summary>
    public new string? Hint => _isEdit
        ? (Field.Hint ?? "Оставьте пустым, чтобы не менять")
        : Field.Hint;

    [ObservableProperty]
    private string _value = "";

    protected override object? RawValue => Value;

    public override bool Validate()
    {
        Error = null;
        if (IsViewMode) return true;
        if (string.IsNullOrWhiteSpace(Value))
        {
            // при создании пароль обязателен, при редактировании — можно оставить пустым
            if (_required && !_isEdit)
                Error = "Укажите пароль для входа";
        }
        else if (Value.Trim().Length < 3)
        {
            Error = "Пароль — минимум 3 символа";
        }
        return Error is null;
    }
}

public sealed partial class DateFieldEditorViewModel : FieldEditorViewModel
{
    public DateFieldEditorViewModel(IFieldView field, DateTime initial, bool isViewMode)
        : base(field, isViewMode)
    {
        _date = initial.Date;
        _time = initial.TimeOfDay;
    }

    [ObservableProperty]
    private DateTime? _date;

    [ObservableProperty]
    private TimeSpan? _time;

    protected override object? RawValue => (Date ?? DateTime.Today) + (Time ?? TimeSpan.Zero);

    public override bool Validate()
    {
        Error = Date is null && Field.Required ? "Укажите дату" : null;
        return Error is null;
    }
}

public partial class RecordEditorViewModel : ViewModelBase
{
    private readonly ITableDefinition _definition;
    private readonly IApiClient _api;
    private readonly object _entity;

    private RecordEditorViewModel(ITableDefinition definition, object entity, EditorMode mode, IReadOnlyList<FieldEditorViewModel> fields, IApiClient api)
    {
        _definition = definition;
        _entity = entity;
        Mode = mode;
        Fields = fields;
        _api = api;
    }

    public static async Task<RecordEditorViewModel> CreateAsync(
        ITableDefinition definition, object entity, EditorMode mode, IApiClient api)
    {
        var snapshot = await DataSnapshot.LoadAsync(api);
        var isView = mode == EditorMode.View;
        var isCreate = mode == EditorMode.Create;
        var fields = definition.Fields
            .Select(f => CreateFieldEditor(f, entity, snapshot, isView, isCreate))
            .ToList();
        return new RecordEditorViewModel(definition, entity, mode, fields, api);
    }

    private static FieldEditorViewModel CreateFieldEditor(IFieldView field, object entity, DataSnapshot snapshot, bool isView, bool isCreate)
    {
        var initial = field.GetValue(entity);
        return field.Kind switch
        {
            FieldKind.Text => new TextFieldEditorViewModel(field, initial?.ToString() ?? "", isView, multiline: false),
            FieldKind.Multiline => new TextFieldEditorViewModel(field, initial?.ToString() ?? "", isView, multiline: true),
            FieldKind.Int => new NumberFieldEditorViewModel(field, isCreate && initial is 0 ? "" : initial?.ToString() ?? "", isView, isFloat: false),
            FieldKind.Float => new NumberFieldEditorViewModel(field, isCreate && initial is 0.0 ? "" : FormatFloat(initial), isView, isFloat: true),
            FieldKind.Bool => new BoolFieldEditorViewModel(field, initial is true, isView),
            FieldKind.Password => new PasswordFieldEditorViewModel(field, isView, isCreate),
            FieldKind.Combo => CreateComboEditor(field, initial, snapshot, isView, isCreate),
            FieldKind.DateTime => new DateFieldEditorViewModel(field, initial is DateTime dt ? dt : DateTime.Today, isView),
            _ => throw new ArgumentOutOfRangeException(),
        };
    }

    private static ComboFieldEditorViewModel CreateComboEditor(IFieldView field, object? initial,
        DataSnapshot snapshot, bool isView, bool isCreate)
    {
        var items = field.GetComboItems(snapshot);
        var selected = initial is null
            ? null
            : items.FirstOrDefault(i => Equals(i.Key, initial))
              // код роли из БД может отличаться регистром — находим и так
              ?? items.FirstOrDefault(i => string.Equals(i.Key?.ToString(), initial.ToString(),
                  StringComparison.OrdinalIgnoreCase));
        return new ComboFieldEditorViewModel(field, items, selected, isView,
            isLocked: !isView && !isCreate && field.LockOnEdit);
    }

    private static string FormatFloat(object? value)
        => value is double d ? d.ToString("0.###", System.Globalization.CultureInfo.GetCultureInfo("ru-RU")) : "";


    public EditorMode Mode { get; }

    public string WindowTitle => Mode switch
    {
        EditorMode.Create => $"Добавление — {_definition.Singular.ToLowerInvariant()}",
        EditorMode.Edit => $"Редактирование — {_definition.Describe(_entity)}",
        _ => $"Просмотр — {_definition.Describe(_entity)}",
    };

    public string SaveTitle => Mode == EditorMode.Create ? "Создать" : "Обновить";

    public bool IsViewMode => Mode == EditorMode.View;

    public IReadOnlyList<FieldEditorViewModel> Fields { get; }

    [ObservableProperty]
    private string? _errorBanner;

    /// <summary>Окно записи подписывается и закрывается с результатом.</summary>
    public event Action<bool>? CloseRequested;

    [ObservableProperty]
    private bool _isSaving;

    /// <summary>Пользователь нажал «Отмена»/«Закрыть» — закрыть окно без сохранения.</summary>
    [RelayCommand]
    public void Cancel() => CloseRequested?.Invoke(false);

    public void Close(bool result) => CloseRequested?.Invoke(result);

    public bool ValidateAll()
    {
        var ok = Fields.Aggregate(true, (current, field) => current & field.Validate());
        OnPropertyChanged(nameof(Fields)); // перерисовать сообщения об ошибках
        return ok;
    }

    [RelayCommand]
    public async Task SaveAsync()
    {
        if (IsSaving) return;
        if (!ValidateAll())
        {
            ErrorBanner = "Проверьте правильность заполнения полей.";
            return;
        }

        try
        {
            IsSaving = true;
            foreach (var field in Fields)
                field.Apply(_entity);

            if (Mode == EditorMode.Create)
                await _definition.CreateAsync(_api, _entity);
            else
                await _definition.UpdateAsync(_api, _entity);

            Close(true);
        }
        catch (ApiException ex)
        {
            // Ошибка от сервера/БД (например, триггер или дубликат): показываем
            // человекочитаемый текст прямо в окне и пишем в журнал ошибок.
            var human = ApiErrorText.Humanize(ex.Message);
            ErrorBanner = ex.StatusCode switch
            {
                409 => $"Сохранить не удалось: {human}",
                400 => $"Некорректный запрос: {human}",
                404 => "Запись не найдена (возможно, её удалили в другой сессии).",
                _ => $"Ошибка сервера: {human}",
            };
            ErrorLog.Report(ex, $"Окно «{WindowTitle}»", ErrorSeverity.Error);
        }
        catch (Exception ex)
        {
            ErrorBanner = "Не удалось связаться с сервером. Проверьте, что сервер запущен, и повторите сохранение.";
            ErrorLog.Report(ex, $"Окно «{WindowTitle}»", ErrorSeverity.Error);
        }
        finally
        {
            IsSaving = false;
        }
    }
}
