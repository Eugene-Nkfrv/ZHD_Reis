using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using ZhdReis.Services;

namespace ZhdReis.Models;

// ============================================================================
// Дескрипторы таблиц: колонки для списка и поля для окна записи.
// Именно здесь описывается, какие колонки показать, как отрисовать ячейку
// (текст/бейдж), какие поля редактировать и как их валидировать.
// ============================================================================

public enum ColumnAlign { Left, Center }

public interface IColumnView
{
    string Header { get; }
    double Weight { get; }
    ColumnAlign Align { get; }
    /// <summary>Текст для поиска по строке.</summary>
    string SearchText(object row, DataSnapshot snap);
    /// <summary>Визуальное значение ячейки: string | TextCell | BadgeCell.</summary>
    ControlCell Render(object row, DataSnapshot snap);
}

/// <summary>Результат рендера ячейки — упрощённый union.</summary>
public readonly struct ControlCell
{
    public ControlCell(object value) { Value = value; }
    public object Value { get; }
    public bool IsBadge => Value is BadgeCell;
}

public sealed class Column<T> : IColumnView where T : class
{
    public required string Header { get; init; }
    public double Weight { get; init; } = 1;
    public ColumnAlign Align { get; init; } = ColumnAlign.Left;
    /// <summary>Текст в ячейке. Возвращает string | TextCell | BadgeCell.</summary>
    public required Func<T, DataSnapshot, object> Render { get; init; }

    string IColumnView.Header => Header;
    double IColumnView.Weight => Weight;
    ColumnAlign IColumnView.Align => Align;

    string IColumnView.SearchText(object row, DataSnapshot snap)
        => CellToSearchText(Render((T)row, snap));

    ControlCell IColumnView.Render(object row, DataSnapshot snap)
        => new(Render((T)row, snap));

    internal static string CellToSearchText(object cell) => cell switch
    {
        BadgeCell b => b.Text,
        TextCell t => t.Text,
        null => "",
        _ => cell.ToString() ?? "",
    };
}

public enum FieldKind { Text, Multiline, Int, Float, Bool, Combo, DateTime, Password }

/// <summary>Элемент выпадающего списка: Key — значение FK (int) или сам объект (строка роли).</summary>
public sealed record ComboItem(object Key, string Display)
{
    // ToString без переопределения печатал бы «ComboItem { Key = 1, Display = №1 · Д-1 }»
    // во всех ComboBox без ItemTemplate — именно этот «отладочный» текст пользователь
    // и видел в выпадающих списках. Теперь в любом месте показывается Display.
    public override string ToString() => Display ?? "";
}

public interface IFieldView
{
    string Label { get; }
    FieldKind Kind { get; }
    bool Required { get; }
    double Min { get; }
    double Max { get; }
    int? MaxLength { get; }
    string? Hint { get; }
    /// <summary>Поле нельзя менять при редактировании существующей записи
    /// (например, роль пользователя: её смену запрещает триггер БД).</summary>
    bool LockOnEdit { get; }
    object? GetValue(object entity);
    void SetValue(object entity, object? rawValue);
    IReadOnlyList<ComboItem> GetComboItems(DataSnapshot snap);
}

public sealed class Field<T> : IFieldView where T : class
{
    public required string Label { get; init; }
    public required FieldKind Kind { get; init; }
    public bool Required { get; init; }
    public double Min { get; init; } = double.MinValue;
    public double Max { get; init; } = double.MaxValue;
    public int? MaxLength { get; init; }
    public string? Hint { get; init; }
    /// <summary>Поле доступно только при создании записи (при редактировании блокируется).</summary>
    public bool LockOnEdit { get; init; }
    public required Func<T, object?> Get { get; init; }
    public required Action<T, object?> Set { get; init; }
    public Func<DataSnapshot, IReadOnlyList<ComboItem>>? ComboItems { get; init; }

    string IFieldView.Label => Label;
    FieldKind IFieldView.Kind => Kind;
    bool IFieldView.Required => Required;
    double IFieldView.Min => Min;
    double IFieldView.Max => Max;
    int? IFieldView.MaxLength => MaxLength;
    string? IFieldView.Hint => Hint;
    bool IFieldView.LockOnEdit => LockOnEdit;
    object? IFieldView.GetValue(object entity) => Get((T)entity);
    void IFieldView.SetValue(object entity, object? rawValue) => Set((T)entity, rawValue);
    IReadOnlyList<ComboItem> IFieldView.GetComboItems(DataSnapshot snap) => ComboItems?.Invoke(snap) ?? Array.Empty<ComboItem>();
}

public interface ITableDefinition
{
    /// <summary>Заголовок во множественном числе — для пилюли-переключателя.</summary>
    string Title { get; }
    /// <summary>Заголовок в единственном числе — для заголовков окон.</summary>
    string Singular { get; }
    /// <summary>Слово в винительном падеже для кнопки «+ Добавить …» (например, «станцию»).</summary>
    string AddWord { get; }
    bool IsReadOnly { get; }
    Type EntityType { get; }
    IReadOnlyList<IColumnView> Columns { get; }
    IReadOnlyList<IFieldView> Fields { get; }

    Task<IReadOnlyList<object>> LoadAsync(IApiClient api);
    Task<object> CreateAsync(IApiClient api, object entity);
    Task UpdateAsync(IApiClient api, object entity);
    Task DeleteAsync(IApiClient api, object entity);
    object CreateNew();

    string Describe(object entity);
}

public sealed class EntityTableDefinition<T> : ITableDefinition where T : EntityBase, new()
{
    public required string Title { get; init; }
    public required string Singular { get; init; }
    public required string AddWord { get; init; }
    public bool IsReadOnly { get; init; }
    public required Func<IApiClient, Task<IReadOnlyList<T>>> Load { get; init; }
    public required IReadOnlyList<Column<T>> Columns { get; init; }
    public required IReadOnlyList<Field<T>> Fields { get; init; }
    public Func<T, string>? DescribeExtra { get; init; }

    public Type EntityType => typeof(T);
    IReadOnlyList<IColumnView> ITableDefinition.Columns => Columns;
    IReadOnlyList<IFieldView> ITableDefinition.Fields => Fields;

    public async Task<IReadOnlyList<object>> LoadAsync(IApiClient api)
    {
        var rows = await Load(api);
        return rows.Cast<object>().ToList();
    }

    public async Task<object> CreateAsync(IApiClient api, object entity)
        => await api.CreateAsync((T)entity);

    public Task UpdateAsync(IApiClient api, object entity) => api.UpdateAsync((T)entity);
    public Task DeleteAsync(IApiClient api, object entity) => api.DeleteAsync<T>(((T)entity).Id);

    public object CreateNew() => new T();

    public string Describe(object entity)
    {
        var e = (T)entity;
        var extra = DescribeExtra?.Invoke(e);
        return extra is { Length: > 0 } ? $"{Singular} №{e.Id} «{extra}»" : $"{Singular} №{e.Id}";
    }
}

public sealed record SectionDefinition(string Title, string IconPath, IReadOnlyList<ITableDefinition> Tables);

// ============================================================================
// Каталог разделов и формулы форматирования.
// ============================================================================

public static class Schema
{
    private static readonly CultureInfo Ru = new("ru-RU");

    public static bool IsPlannerRole(string? roleCode)
    => roleCode is not null
       && (string.Equals(roleCode, "PLANNER", StringComparison.OrdinalIgnoreCase)
           || string.Equals(roleCode, "планировщик", StringComparison.OrdinalIgnoreCase));

    public static bool IsDispatcherRole(string? roleCode)
        => roleCode is not null
           && (string.Equals(roleCode, "DISPATCHER", StringComparison.OrdinalIgnoreCase)
               || string.Equals(roleCode, "диспетчер", StringComparison.OrdinalIgnoreCase));

    /// <summary>Разделы бокового меню (кроме страницы карты).</summary>
    public static IReadOnlyList<SectionDefinition> BuildSections(string? roleCode = null)
    {
        bool isPlanner = IsPlannerRole(roleCode);
        bool isDispatcher = IsDispatcherRole(roleCode);

        if (isPlanner)
        {
             var exploitation = new List<ITableDefinition>
            {
                Routes(true),
                RouteSegments(true),
                Incidents(true)
            };

            return new SectionDefinition[]
            {
                new SectionDefinition("Станции и депо", Icons.House, new ITableDefinition[]
                {
                    Stations(false), Depots(false),
                }),
                new SectionDefinition("Локомотивы и вагоны", Icons.Plus, new ITableDefinition[]
                {
                    Locomotives(false), Wagons(false),
                }),
                new SectionDefinition("Бригады", Icons.People, new ITableDefinition[]
                {
                    LocomotiveCrews(false), TechnicalCrews(false),
                }),
                new SectionDefinition("Эксплуатация", Icons.Journal, exploitation),
            };
        }
        else if (isDispatcher)
        {
            var exploitation = new List<ITableDefinition>
            {
                Routes(true),
                RouteSegments(true),
                Stations(true),
                Depots(true),
                Locomotives(true),
                Wagons(true),

            };

            return new SectionDefinition[]
            {

                new SectionDefinition("Состав", Icons.House, new ITableDefinition[]
                {
                    Trains(false),
                }),
                new SectionDefinition("Бригады", Icons.People, new ITableDefinition[]
                {
                    LocomotiveCrews(false), TechnicalCrews(false),
                }),
                new SectionDefinition("Инциденты", Icons.Journal, new ITableDefinition[]
                {
                    Incidents(false)
                }),
                new SectionDefinition("Эксплуатация", Icons.Journal, exploitation),
            };
        }
               else
        {
            var exploitation = new List<ITableDefinition>
            {
                Routes(true),
                RouteSegments(true),
                Stations(true),
                Depots(true),
                Locomotives(true),
                Wagons(true),
                Trains(true),
                LocomotiveCrews(true), TechnicalCrews(true),
                Incidents(true)

            };

            return new SectionDefinition[]
            {
                new SectionDefinition("Эксплуатация", Icons.Journal, exploitation),
            };
        }
    }


    // ---- Станции ------------------------------------------------------------
    private static EntityTableDefinition<Station> Stations(bool IsRead) => new()
    {
        Title = "Станции",
        Singular = "Станция",
        AddWord = "станцию",
        Load = api => api.GetStationsAsync(),
        DescribeExtra = s => s.Name,
        IsReadOnly = IsRead,
        Columns = new Column<Station>[]
        {
            new() { Header = "КОД", Weight = 0.85, Align = ColumnAlign.Center, Render = (s, _) => new TextCell(s.Id.ToString("D5"), mono: true) },
            new() { Header = "НАЗВАНИЕ", Weight = 2.9, Render = (s, _) => new TextCell(s.Name, bold: true) },
            new() { Header = "ПУТЕЙ", Weight = 0.7, Align = ColumnAlign.Center, Render = (s, _) => s.TracksCount.ToString() },
            new() { Header = "ДЛИНА ПУТЕЙ", Weight = 1.05, Align = ColumnAlign.Center, Render = (s, _) => $"{Num(s.TrackLength)} м" },
            new() { Header = "ЭКИПИРОВКА", Weight = 1.2, Render = (s, _) => s.IsEquipAvailable ? new BadgeCell("Доступна", BadgeKind.Green) : new BadgeCell("Нет", BadgeKind.Gray) },
            new() { Header = "ДЕПО", Weight = 1.55, Render = (s, snap) =>
            {
                var depots = snap.DepotsByStation[s.Id].ToList();
                if (depots.Count == 0) return "—";
                return string.Join(", ", depots.Select(d => $"{d.Name} · {Num(snap.LocomotivesByDepot[d.Id].Count())} локо."));
            } },
        },
        Fields = new Field<Station>[]
        {
            // MaxLength = 120: в БД stantion.name — varchar(120), длиннее БД не примет
            new() { Label = "Название", Kind = FieldKind.Text, Required = true, MaxLength = 120, Get = s => s.Name, Set = (s, v) => s.Name = (string?)v ?? "" },
            new() { Label = "Количество путей", Kind = FieldKind.Int, Required = true, Min = 1, Max = 999, Get = s => s.TracksCount, Set = (s, v) => s.TracksCount = (int)(long)v! },
            new() { Label = "Длина путей, м", Kind = FieldKind.Float, Required = true, Min = 1, Max = 20000, Get = s => s.TrackLength, Set = (s, v) => s.TrackLength = (double)v! },
            new() { Label = "Экипировка доступна", Kind = FieldKind.Bool, Get = s => s.IsEquipAvailable, Set = (s, v) => s.IsEquipAvailable = (bool)v! },
            new() { Label = "Широта", Kind = FieldKind.Float, Min = 50, Max = 75, Hint = "59.918", Get = s => s.Latitude == 0 ? null : s.Latitude, Set = (s, v) => s.Latitude = (double?)v ?? 0 },
            new() { Label = "Долгота", Kind = FieldKind.Float, Min = 25, Max = 45, Hint = "30.362", Get = s => s.Longitude == 0 ? null : s.Longitude, Set = (s, v) => s.Longitude = (double?)v ?? 0 },
        },
    };

    // ---- Депо ---------------------------------------------------------------
    private static EntityTableDefinition<Depot> Depots(bool IsRead) => new()
    {
        Title = "Депо",
        Singular = "Депо",
        AddWord = "депо",
        Load = api => api.GetDepotsAsync(),
        IsReadOnly = IsRead,
        DescribeExtra = d => d.Name,
        Columns = new Column<Depot>[]
        {
            new() { Header = "КОД", Weight = 0.85, Align = ColumnAlign.Center, Render = (d, _) => new TextCell(d.Id.ToString("D5"), mono: true) },
            new() { Header = "ДЕПО", Weight = 1.4, Render = (d, _) => new TextCell(d.Name, bold: true) },
            new() { Header = "СТАНЦИЯ", Weight = 2.3, Render = (d, snap) => snap.StationById.TryGetValue(d.IdStation, out var s) ? s.Name : $"№{d.IdStation}" },
            new() { Header = "ЛОКОМОТИВОВ", Weight = 1.2, Align = ColumnAlign.Center, Render = (d, snap) => Num(snap.LocomotivesByDepot[d.Id].Count()) },
        },
        Fields = new Field<Depot>[]
        {
            new() { Label = "Название", Kind = FieldKind.Text, Required = true, MaxLength = 150, Get = d => d.Name, Set = (d, v) => d.Name = (string?)v ?? "" },
            new() { Label = "Станция", Kind = FieldKind.Combo, Required = true, Get = d => d.IdStation, Set = (d, v) => d.IdStation = (int)((ComboItem)v!).Key,
                ComboItems = snap => snap.Stations.OrderBy(s => s.Name).Select(s => new ComboItem(s.Id, $"№{s.Id} · {s.Name}")).ToList() },
        },
    };

    // ---- Локомотивы ---------------------------------------------------------
    private static EntityTableDefinition<Locomotive> Locomotives(bool IsRead) => new()
    {
        Title = "Локомотивы",
        Singular = "Локомотив",
        AddWord = "локомотив",
        Load = api => api.GetLocomotivesAsync(),
        IsReadOnly = IsRead,
        DescribeExtra = l => l.SerialNumber,
        Columns = new Column<Locomotive>[]
        {
            new() { Header = "КОД", Weight = 0.85, Align = ColumnAlign.Center, Render = (l, _) => new TextCell(l.Id.ToString("D5"), mono: true) },
            // колонка «НОМЕР» отсутствовала — а serial_number в БД обязателен (NOT NULL)
            new() { Header = "НОМЕР", Weight = 1.6, Render = (l, _) => new TextCell(l.SerialNumber, bold: true, mono: true) },
            new() { Header = "МОЩНОСТЬ", Weight = 1.2, Align = ColumnAlign.Center, Render = (l, _) => $"{Num(l.Power)} кВт" },
            new() { Header = "ЭКИПИРОВКА", Weight = 1.3, Render = (l, _) => l.NeedEquip ? new BadgeCell("Требуется", BadgeKind.Amber) : new BadgeCell("Не требуется", BadgeKind.Gray) },
            new() { Header = "ДЕПО", Weight = 1.6, Render = (l, snap) => snap.DepotById.TryGetValue(l.IdDepot, out var d) ? d.Name : $"№{l.IdDepot}" },
        },
        Fields = new Field<Locomotive>[]
        {
            // форма не запрашивала заводской номер → INSERT без serial_number падал (NOT NULL)
            new() { Label = "Заводской номер", Kind = FieldKind.Text, Required = true, MaxLength = 20, Hint = "ТЭП70БС-0842", Get = l => l.SerialNumber, Set = (l, v) => l.SerialNumber = (string?)v ?? "" },
            new() { Label = "Мощность, кВт", Kind = FieldKind.Int, Required = true, Min = 1, Max = 99999, Get = l => l.Power, Set = (l, v) => l.Power = (int)(long)v! },
            new() { Label = "Требуется экипировка", Kind = FieldKind.Bool, Get = l => l.NeedEquip, Set = (l, v) => l.NeedEquip = (bool)v! },
            new() { Label = "Депо", Kind = FieldKind.Combo, Required = true, Get = l => l.IdDepot, Set = (l, v) => l.IdDepot = (int)((ComboItem)v!).Key,
                ComboItems = snap => snap.Depots.OrderBy(d => d.Name).Select(d => new ComboItem(d.Id, $"№{d.Id} · {d.Name}")).ToList() },
        },
    };

    // ---- Вагоны -------------------------------------------------------------
    private static EntityTableDefinition<Wagon> Wagons(bool IsRead) => new()
    {
        Title = "Вагоны",
        Singular = "Вагон",
        AddWord = "вагон",
        Load = api => api.GetWagonsAsync(),
        IsReadOnly = IsRead,
        DescribeExtra = w => w.Number,
        Columns = new Column<Wagon>[]
        {
            new() { Header = "КОД", Weight = 0.85, Align = ColumnAlign.Center, Render = (w, _) => new TextCell(w.Id.ToString("D5"), mono: true) },
            // колонка «НОМЕР» отсутствовала — а wagon.number в БД обязателен и уникален
            new() { Header = "НОМЕР", Weight = 1.4, Render = (w, _) => new TextCell(w.Number, bold: true, mono: true) },
            new() { Header = "МАССА", Weight = 1.0, Align = ColumnAlign.Center, Render = (w, _) => $"{w.Weight.ToString("0.0", Ru)} т" },
            new() { Header = "ДЛИНА", Weight = 1.0, Align = ColumnAlign.Center, Render = (w, _) => $"{w.Length.ToString("0.0", Ru)} м" },
        },
        Fields = new Field<Wagon>[]
        {
            // формы не было поля «Номер» → CREATE всегда падал: wagon.number NOT NULL
            new() { Label = "Номер вагона", Kind = FieldKind.Text, Required = true, MaxLength = 20, Hint = "0041-66", Get = w => w.Number, Set = (w, v) => w.Number = (string?)v ?? "" },
            new() { Label = "Масса, т", Kind = FieldKind.Float, Required = true, Min = 1, Max = 500, Get = w => w.Weight, Set = (w, v) => w.Weight = (double)v! },
            new() { Label = "Длина, м", Kind = FieldKind.Float, Required = true, Min = 1, Max = 40, Get = w => w.Length, Set = (w, v) => w.Length = (double)v! },
        },
    };

    // ---- Локомотивные бригады -----------------------------------------------
    private static EntityTableDefinition<LocomotiveCrew> LocomotiveCrews(bool IsRead) => new()
    {
        Title = "Локомотивные",
        Singular = "Локомотивная бригада",
        AddWord = "бригаду",
        Load = api => api.GetLocomotiveCrewsAsync(),
        IsReadOnly = IsRead,
        Columns = new Column<LocomotiveCrew>[]
        {
            new() { Header = "КОД", Weight = 0.85, Align = ColumnAlign.Center, Render = (c, _) => new TextCell(c.Id.ToString("D5"), mono: true) },
            new() { Header = "ДЕПО", Weight = 1.8, Render = (c, snap) => snap.DepotById.TryGetValue(c.IdDepot, out var d) ? d.Name : $"№{c.IdDepot}" },
            new() { Header = "СТАЖ", Weight = 1.2, Align = ColumnAlign.Center, Render = (c, _) => $"{c.WorkExperience} {GeoMath.PluralRu(c.WorkExperience, "год", "года", "лет")}" },
        },
        Fields = new Field<LocomotiveCrew>[]
        {
            new() { Label = "Депо", Kind = FieldKind.Combo, Required = true, Get = c => c.IdDepot, Set = (c, v) => c.IdDepot = (int)((ComboItem)v!).Key,
                ComboItems = snap => snap.Depots.OrderBy(d => d.Name).Select(d => new ComboItem(d.Id, $"№{d.Id} · {d.Name}")).ToList() },
            new() { Label = "Стаж, лет", Kind = FieldKind.Int, Required = true, Min = 0, Max = 60, Get = c => c.WorkExperience, Set = (c, v) => c.WorkExperience = (int)(long)v! },
        },
    };

    // ---- Технические бригады ------------------------------------------------
    private static EntityTableDefinition<TechnicalCrew> TechnicalCrews(bool IsRead) => new()
    {
        Title = "Технические",
        Singular = "Техническая бригада",
        AddWord = "бригаду",
        Load = api => api.GetTechnicalCrewsAsync(),
        IsReadOnly = IsRead,
        Columns = new Column<TechnicalCrew>[]
        {
            new() { Header = "КОД", Weight = 0.85, Align = ColumnAlign.Center, Render = (c, _) => new TextCell(c.Id.ToString("D5"), mono: true) },
            new() { Header = "СПЕЦИАЛИЗАЦИЯ", Weight = 2.2, Render = (c, _) => c.Specialization },
            new() { Header = "КВАЛИФИКАЦИЯ", Weight = 1.3, Align = ColumnAlign.Center, Render = (c, _) => c.Qualification },
            new() { Header = "ДЕПО", Weight = 1.5, Render = (c, snap) => snap.DepotById.TryGetValue(c.IdDepot, out var d) ? d.Name : $"№{c.IdDepot}" },
        },
        Fields = new Field<TechnicalCrew>[]
        {
            new() { Label = "Специализация", Kind = FieldKind.Text, Required = true, MaxLength = 100, Get = c => c.Specialization, Set = (c, v) => c.Specialization = (string?)v ?? "" },
            new() { Label = "Квалификация", Kind = FieldKind.Text, Required = true, MaxLength = 50, Get = c => c.Qualification, Set = (c, v) => c.Qualification = (string?)v ?? "" },
            new() { Label = "Депо", Kind = FieldKind.Combo, Required = true, Get = c => c.IdDepot, Set = (c, v) => c.IdDepot = (int)((ComboItem)v!).Key,
                ComboItems = snap => snap.Depots.OrderBy(d => d.Name).Select(d => new ComboItem(d.Id, $"№{d.Id} · {d.Name}")).ToList() },
        },
    };


    // ---- Маршруты (только просмотр) -----------------------------------------
    private static EntityTableDefinition<Route> Routes(bool IsRead) => new()
    {
        Title = "Маршруты",
        Singular = "Маршрут",
        AddWord = "маршрут",
        Load = api => api.GetRoutesAsync(),
        IsReadOnly = IsRead,
        Columns = new Column<Route>[]
        {
            new() { Header = "КОД", Weight = 0.85, Align = ColumnAlign.Center, Render = (r, _) => new TextCell($"М-{r.Id:00}", mono: true) },
            new() { Header = "ПЛАНИРОВЩИК", Weight = 1.6, Render = (r, snap) => snap.UserById.TryGetValue(r.IdPlanner, out var u)
                ? new BadgeCell($"Планировщик №{u.Id}", BadgeKind.Blue)
                : new BadgeCell($"Планировщик №{r.IdPlanner}", BadgeKind.Gray) },
        },
        Fields = new Field<Route>[]
        {
            // Раньше фильтр сравнивал role_code == "планировщик" — на БД с кодами
            // PLANNER список планировщиков был ПУСТ (и в форме, и при просмотре).
            new() { Label = "Планировщик", Kind = FieldKind.Combo, Required = true, Get = r => r.IdPlanner, Set = (r, v) => r.IdPlanner = (int)((ComboItem)v!).Key,
                ComboItems = snap => snap.Users.Where(snap.IsPlanner).OrderBy(u => u.Login).Select(u => new ComboItem(u.Id, $"{u.Login} · {snap.RoleNameOf(u, "Планировщик")}")).ToList() },
        },
    };

    // ---- Участки маршрутов (только просмотр) -------------------------------
    private static EntityTableDefinition<RouteSegment> RouteSegments(bool IsRead) => new()
    {
        Title = "Участки маршрутов",
        Singular = "Участок маршрута",
        AddWord = "участок",
        IsReadOnly = IsRead,
        Load = api => api.GetRouteSegmentsAsync(),
        Columns = new Column<RouteSegment>[]
        {
            new() { Header = "КОД", Weight = 0.8, Align = ColumnAlign.Center, Render = (s, _) => new TextCell($"У-{s.Id:00}", mono: true) },
            new() { Header = "УЧАСТОК", Weight = 2.8, Render = (s, snap) => $"{snap.StationById.GetValueOrDefault(s.IdStartStation)?.Name} → {snap.StationById.GetValueOrDefault(s.IdEndStation)?.Name}" },
            new() { Header = "ДЛИНА", Weight = 1.0, Align = ColumnAlign.Center, Render = (s, snap) => SegmentKm(s, snap) },
            new() { Header = "ВРЕМЯ", Weight = 1.0, Align = ColumnAlign.Center, Render = (s, _) => GeoMath.FormatTravelTime(s.TravelTime) },
            new() { Header = "СТАТУС", Weight = 1.3, Render = (s, snap) => snap.IncidentsBySegment[s.Id].Any()
                ? new BadgeCell("⚠ Инцидент", BadgeKind.Red)
                : new BadgeCell("✓ Норма", BadgeKind.Green) },
        },
        Fields = new Field<RouteSegment>[]
        {
            new() { Label = "Станция отправления", Kind = FieldKind.Combo, Required = true, Get = s => s.IdStartStation, Set = (s, v) => s.IdStartStation = (int)((ComboItem)v!).Key,
                ComboItems = snap => snap.Stations.OrderBy(x => x.Name).Select(x => new ComboItem(x.Id, $"№{x.Id} · {x.Name}")).ToList() },
            new() { Label = "Станция прибытия", Kind = FieldKind.Combo, Required = true, Get = s => s.IdEndStation, Set = (s, v) => s.IdEndStation = (int)((ComboItem)v!).Key,
                ComboItems = snap => snap.Stations.OrderBy(x => x.Name).Select(x => new ComboItem(x.Id, $"№{x.Id} · {x.Name}")).ToList() },
            new() { Label = "Время в пути, мин", Kind = FieldKind.Int, Required = true, Min = 1, Max = 9999, Get = s => s.TravelTime, Set = (s, v) => s.TravelTime = (int)(long)v! },
        },
    };

    // ---- Составы (только просмотр) ------------------------------------------
    private static EntityTableDefinition<Train> Trains(bool IsRead) => new()
    {
        Title = "Составы",
        Singular = "Состав",
        AddWord = "состав",
        IsReadOnly = IsRead,
        Load = api => api.GetTrainsAsync(),
        Columns = new Column<Train>[]
        {
            new() { Header = "КОД", Weight = 0.8, Align = ColumnAlign.Center, Render = (t, _) => new TextCell($"С-{t.Id:000}", mono: true) },
            new() { Header = "ЛОКОМОТИВ", Weight = 1.6, Render = (t, snap) => snap.LocomotiveById.TryGetValue(t.IdLocomotive, out var l)
                ? $"№{l.Id} · {l.SerialNumber} · {Num(l.Power)} кВт" : $"№{t.IdLocomotive}" },
            new() { Header = "ВАГОНОВ", Weight = 0.9, Align = ColumnAlign.Center, Render = (t, _) => t.WagonsCount },
            new() { Header = "БРИГАДА", Weight = 1.0, Align = ColumnAlign.Center, Render = (t, _) => $"№{t.IdLocomotiveCrew}" },
        },
        Fields = new Field<Train>[]
        {
            new() { Label = "Локомотив", Kind = FieldKind.Combo, Required = true, Get = t => t.IdLocomotive, Set = (t, v) => t.IdLocomotive = (int)((ComboItem)v!).Key,
                ComboItems = snap => snap.Locomotives.OrderBy(l => l.Id).Select(l => new ComboItem(l.Id, $"№{l.Id} · {l.SerialNumber} · {Num(l.Power)} кВт" + (l.NeedEquip ? " · экип." : ""))).ToList() },
            new() { Label = "Локомотивная бригада", Kind = FieldKind.Combo, Required = true, Get = t => t.IdLocomotiveCrew, Set = (t, v) => t.IdLocomotiveCrew = (int)((ComboItem)v!).Key,
                ComboItems = snap => snap.LocomotiveCrews.OrderBy(c => c.Id).Select(c => new ComboItem(c.Id, $"Бригада №{c.Id}")).ToList() },
        },
    };

    // ---- Рейсы (только просмотр) --------------------------------------------
    private static EntityTableDefinition<Trip> Trips(bool IsRead) => new()
    {
        Title = "Рейсы",
        Singular = "Рейс",
        AddWord = "рейс",
        IsReadOnly = IsRead,
        Load = api => api.GetTripsAsync(),
        Columns = new Column<Trip>[]
        {
            new() { Header = "КОД", Weight = 0.8, Align = ColumnAlign.Center, Render = (t, _) => new TextCell($"Р-{t.Id:000}", mono: true) },
            new() { Header = "МАРШРУТ", Weight = 1.3, Render = (t, snap) => snap.RouteById.TryGetValue(t.IdRoute, out var r) ? $"Маршрут №{r.Id}" : $"№{t.IdRoute}" },
            new() { Header = "СОСТАВ", Weight = 1.1, Align = ColumnAlign.Center, Render = (t, snap) => snap.TrainById.TryGetValue(t.IdTrain, out var tr) ? $"Состав №{tr.Id}" : $"№{t.IdTrain}" },
            new() { Header = "НАЧАЛО", Weight = 1.5, Align = ColumnAlign.Center, Render = (t, _) => t.StartDatetime.ToString("dd.MM.yyyy HH:mm") },
            new() { Header = "ОКОНЧАНИЕ", Weight = 1.5, Align = ColumnAlign.Center, Render = (t, _) => t.EndDatetime.ToString("dd.MM.yyyy HH:mm") },
        },
        Fields = new Field<Trip>[]
        {
            new() { Label = "Маршрут", Kind = FieldKind.Combo, Required = true, Get = t => t.IdRoute, Set = (t, v) => t.IdRoute = (int)((ComboItem)v!).Key,
                ComboItems = snap => snap.Routes.OrderBy(r => r.Id).Select(r => new ComboItem(r.Id, $"Маршрут №{r.Id}")).ToList() },
            new() { Label = "Состав", Kind = FieldKind.Combo, Required = true, Get = t => t.IdTrain, Set = (t, v) => t.IdTrain = (int)((ComboItem)v!).Key,
                ComboItems = snap => snap.Trains.OrderBy(x => x.Id).Select(x => new ComboItem(x.Id, $"Состав №{x.Id}")).ToList() },
            new() { Label = "Дата и время начала", Kind = FieldKind.DateTime, Required = true, Get = t => t.StartDatetime, Set = (t, v) => t.StartDatetime = (DateTime)v! },
            new() { Label = "Дата и время окончания", Kind = FieldKind.DateTime, Required = true, Get = t => t.EndDatetime, Set = (t, v) => t.EndDatetime = (DateTime)v! },
        },
    };

    // ---- Инциденты (только просмотр) ----------------------------------------
    private static EntityTableDefinition<Incident> Incidents(bool IsRead) => new()
    {
        Title = "Инциденты",
        Singular = "Инцидент",
        AddWord = "инцидент",
        IsReadOnly = IsRead,
        Load = api => api.GetIncidentsAsync(),
        DescribeExtra = i => i.Name,
        Columns = new Column<Incident>[]
        {
            new() { Header = "КОД", Weight = 0.8, Align = ColumnAlign.Center, Render = (i, _) => new TextCell(i.Name, mono: true, bold: true) },
            new() { Header = "РЕЙС", Weight = 1.0, Align = ColumnAlign.Center, Render = (i, snap) => i.IdTrip is { } tripId && snap.TripById.TryGetValue(tripId, out var t) ? $"Р-{t.Id:000}" : (i.IdTrip is null ? "—" : $"№{i.IdTrip}") },
            new() { Header = "СОСТАВ", Weight = 1.0, Align = ColumnAlign.Center, Render = (i, snap) => i.IdTrain is { } trainId && snap.TrainById.TryGetValue(trainId, out var tr) ? $"С-{tr.Id:000}" : (i.IdTrain is null ? "—" : $"№{i.IdTrain}") },
            new() { Header = "ДИСПЕТЧЕР", Weight = 1.4, Render = (i, snap) => snap.UserById.TryGetValue(i.IdDispatcher, out var u) ? $"Диспетчер №{u.Id}" : $"№{i.IdDispatcher}" },
            new() { Header = "УЧАСТОК", Weight = 2.6, Render = (i, snap) => i.IdSegment is { } segId && snap.SegmentById.TryGetValue(segId, out var s)
                ? $"У-{s.Id:00} · {snap.StationById.GetValueOrDefault(s.IdStartStation)?.Name} → {snap.StationById.GetValueOrDefault(s.IdEndStation)?.Name}"
                : (i.IdSegment is null ? "—" : $"№{i.IdSegment}") },
        },
        Fields = new Field<Incident>[]
        {
            new() { Label = "Название", Kind = FieldKind.Text, Required = true, MaxLength = 150, Get = i => i.Name, Set = (i, v) => i.Name = (string?)v ?? "" },
            new() { Label = "Описание", Kind = FieldKind.Multiline, Required = true, MaxLength = 500, Get = i => i.Description, Set = (i, v) => i.Description = (string?)v ?? "" },
            new() { Label = "Принятое решение", Kind = FieldKind.Multiline, MaxLength = 500, Get = i => i.SolutionDesc, Set = (i, v) => i.SolutionDesc = (string?)v ?? "" },
            new() { Label = "Рейс", Kind = FieldKind.Combo, Get = i => i.IdTrip, Set = (i, v) => i.IdTrip = (int?)((ComboItem)v!)?.Key ?? null,
                ComboItems = snap => snap.Trips.OrderBy(t => t.Id).Select(t => new ComboItem(t.Id, $"Рейс №{t.Id} · {t.StartDatetime:dd.MM HH:mm}")).ToList() },
            new() { Label = "Состав", Kind = FieldKind.Combo, Get = i => i.IdTrain, Set = (i, v) => i.IdTrain = (int?)((ComboItem)v!)?.Key ?? null,
                ComboItems = snap => snap.Trains.OrderBy(t => t.Id).Select(t => new ComboItem(t.Id, $"Состав №{t.Id}")).ToList() },
            new() { Label = "Диспетчер", Kind = FieldKind.Combo, Required = true, Get = i => i.IdDispatcher, Set = (i, v) => i.IdDispatcher = (int)((ComboItem)v!).Key,
                ComboItems = snap => snap.Users.Where(snap.IsDispatcher).OrderBy(u => u.Login).Select(u => new ComboItem(u.Id, $"{u.Login} · {snap.RoleNameOf(u, "Диспетчер")}")).ToList() },
            new() { Label = "Участок", Kind = FieldKind.Combo, Get = i => i.IdSegment, Set = (i, v) => i.IdSegment = (int?)((ComboItem)v!)?.Key ?? null,
                ComboItems = snap => snap.Segments.OrderBy(s => s.Id).Select(s => new ComboItem(s.Id,
                    $"У-{s.Id:00} · {snap.StationById.GetValueOrDefault(s.IdStartStation)?.Name} → {snap.StationById.GetValueOrDefault(s.IdEndStation)?.Name}")).ToList() },
        },
    };

    // ---- Вспомогательные форматы -------------------------------------------
    public static string Num(object value) => string.Format(Ru, "{0:N0}", value);

    public static string SegmentKm(RouteSegment s, DataSnapshot snap)
    {
        var a = snap.StationById.GetValueOrDefault(s.IdStartStation);
        var b = snap.StationById.GetValueOrDefault(s.IdEndStation);
        if (a is null || b is null || (a.Latitude == 0 && a.Longitude == 0) || (b.Latitude == 0 && b.Longitude == 0)) return "—";
        var km = GeoMath.HaversineKm(a.Latitude, a.Longitude, b.Latitude, b.Longitude);
        return $"{Math.Round(km)} км";
    }
}
