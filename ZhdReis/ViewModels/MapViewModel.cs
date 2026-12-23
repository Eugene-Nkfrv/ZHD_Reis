using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Mapsui;
using Mapsui.Layers;
using Mapsui.Nts;
using Mapsui.Projections;
using Mapsui.Styles;
using Mapsui.Tiling;
using NetTopologySuite.Geometries;
using ZhdReis.Models;
using ZhdReis.Services;

namespace ZhdReis.ViewModels;

/// <summary>Строка карточки «Участки маршрутов» на странице карты.</summary>
public sealed class SegmentRowViewModel
{
    public SegmentRowViewModel(RouteSegment segment, DataSnapshot snap)
    {
        Code = $"У-{segment.Id:00}";
        var a = snap.StationById.GetValueOrDefault(segment.IdStartStation);
        var b = snap.StationById.GetValueOrDefault(segment.IdEndStation);
        Title = $"{a?.Name} → {b?.Name}";
        KmText = Schema.SegmentKm(segment, snap);
        TimeText = GeoMath.FormatTravelTime(segment.TravelTime);
        HasIncident = snap.IncidentsBySegment[segment.Id].Any();
    }

    public string Code { get; }
    public string Title { get; }
    public string KmText { get; }
    public string TimeText { get; }
    public bool HasIncident { get; }
}

/// <summary>Строка карточки «Поезда сейчас» — позиция из симуляции сервера.</summary>
public sealed class TrainRowViewModel
{
    public TrainRowViewModel(TrainPosition p, DataSnapshot snap)
    {
        TripText = $"Рейс Р-{p.TripId:000} · состав С-{p.TrainId:000}";
        var a = snap.StationById.GetValueOrDefault(p.FromId);
        var b = snap.StationById.GetValueOrDefault(p.ToId);
        SegmentText = $"У-{p.SegmentId:00} · {a?.Name} → {b?.Name}";
        State = p.State switch
        {
            "en_route" => "в пути",
            "at_start" => "готов к отправлению",
            "at_end" => "у конечной",
            _ => "прибыл",
        };
        ProgressText = $"{Math.Round(p.Progress * 100)}%";
    }

    public string TripText { get; }
    public string SegmentText { get; }
    public string State { get; }
    public string ProgressText { get; }
}

/// <summary>Строка легенды карты: маршрут со своим цветом и конечными станциями
/// (считается из данных — а не зашивается в разметке, чтобы соответствовать БД).</summary>
public sealed record RouteLegendItem(string Code, string Title, string ColorHex);

/// <summary>
/// Страница «Карта сети»: подложка OpenStreetMap, поверх — линии ЖД участка,
/// станции, депо, а также живой слой ПОЕЗДОВ: позиции каждые несколько секунд
/// приходят с сервера (GET /api/simulation/trains), где модуль моделирования
/// вычисляет, на каком участке по расписанию сейчас находится каждый поезд.
/// </summary>
public partial class MapViewModel : ViewModelBase, ISearchAware
{
    // Палитра наложения (из макета)
    private static readonly Color TrunkColor = new(0x1E, 0x5C, 0x8C);
    private static readonly Color MajorStationBorder = new(0x0F, 0x17, 0x2A);
    private static readonly Color MinorStationBorder = new(0x64, 0x74, 0x8B);
    private static readonly Color LabelColor = new(0x33, 0x41, 0x55);
    private static readonly Color DepotColor = new(0x8B, 0x5C, 0xF6);
    private static readonly Color TrainColor = new(0xDC, 0x26, 0x26);

    // Цвета маршрутов (М-01…М-04): каждый маршрут — своя полилиния на карте.
    // Первый цвет совпадает с «главным ходом» из макета, остальные — из той же гаммы.
    private static readonly Color[] RouteColors =
    {
        new(0x1D, 0x4E, 0xD8), // М-01  синий
        new(0x0D, 0x94, 0x88), // М-02  изумрудный
        new(0xD9, 0x77, 0x06), // М-03  янтарный
        new(0x9D, 0x3B, 0xE0), // М-04  фиолетовый
    };

    private const double PixelsPerMeter = 96.0 / 0.0254; // 3779.53

    private readonly IApiClient _api;
    private bool _initialized;
    private DataSnapshot _snapshot = null!;
    private List<Station> _stations = new();
    private List<RouteSegment> _segments = new();
    private HashSet<int> _trunkStationIds = new();

    /// <summary>Слой поездов — обновляется таймером без перестройки всей карты.</summary>
    private MemoryLayer? _trainsLayer;

    /// <summary>Таймер опроса сервера позиций поездов.</summary>
    private System.Timers.Timer? _trainsTimer;

    public MapViewModel(IApiClient api)
    {
        _api = api;
    }

    [ObservableProperty]
    private Map? _map;

    [ObservableProperty]
    private string _scaleText = "Масштаб 1 : —";

    [ObservableProperty]
    private IReadOnlyList<SegmentRowViewModel> _segmentRows = Array.Empty<SegmentRowViewModel>();

    [ObservableProperty]
    private IReadOnlyList<TrainRowViewModel> _trainRows = Array.Empty<TrainRowViewModel>();

    [ObservableProperty]
    private int _segmentFilterIndex;

    /// <summary>Строки легенды «Маршрут М-0N»: цвет + конечные станции из данных.</summary>
    [ObservableProperty]
    private IReadOnlyList<RouteLegendItem> _routeLegend = Array.Empty<RouteLegendItem>();

    /// <summary>Ошибка загрузки карты (сервер недоступен и т.п.); null — всё хорошо.</summary>
    [ObservableProperty]
    private string? _mapError;

    public bool MapErrorVisible => MapError is not null;

    /// <summary>Число поездов, находящихся на линии прямо сейчас.</summary>
    [ObservableProperty]
    private string _trainsSummary = "поезда: загрузка…";

    public IReadOnlyList<string> SegmentFilters { get; } = new[] { "Все участки", "С инцидентами" };

    partial void OnSegmentFilterIndexChanged(int value) => RebuildSegments();

    /// <summary>Вызывается при первом показе страницы; повторяется по кнопке «Повторить».</summary>
    public async Task InitializeAsync()
    {
        if (_initialized) return;
        _initialized = true;
        MapError = null;

        try
        {
            _snapshot = await DataSnapshot.LoadAsync(_api);
            _stations = _snapshot.Stations.Where(s => s.Latitude != 0 && s.Longitude != 0).ToList();
            _segments = _snapshot.Segments.ToList();
            // «Главный ход» — участки, входящие хотя бы в один маршрут (вычисляем,
            // в БД флага IsMain больше нет): на карте они выделены толстой линией.
            _trunkStationIds = new HashSet<int>(
                _segments.SelectMany(s => new[] { s.IdStartStation, s.IdEndStation }));

            BuildMap();
            RebuildSegments();
            RebuildLegend();
            await RefreshTrainsAsync();

            // Живой слой поездов: опрос сервера каждые 5 секунд.
            _trainsTimer = new System.Timers.Timer(5000) { AutoReset = true };
            _trainsTimer.Elapsed += async (_, _) => await RefreshTrainsAsync();
            _trainsTimer.Start();
        }
        catch (Exception ex)
        {
            // Карта без данных не рисуется: раньше любое исключение здесь
            // роняло приложение; теперь показываем сообщение и кнопку «Повторить».
            _initialized = false;
            MapError = "Не удалось загрузить карту: сервер недоступен или вернул ошибку. "
                     + "Нажмите «Повторить» после запуска сервера.";
            OnPropertyChanged(nameof(MapErrorVisible));
            ErrorLog.Report(ex, "Карта сети", ErrorSeverity.Error);
        }
    }

    /// <summary>Повторить загрузку после ошибки.</summary>
    [RelayCommand]
    public Task RetryAsync() => InitializeAsync();

    /// <summary>Легенда маршрутов: цвет и конечные станции считаются из БД.</summary>
    private void RebuildLegend()
    {
        var items = new List<RouteLegendItem>();
        foreach (var route in _snapshot.Routes.OrderBy(r => r.Id))
        {
            if (!_snapshot.SegmentsOfRoute.TryGetValue(route.Id, out var chain) || chain.Count == 0)
                continue;
            var first = chain[0];
            var last = chain[^1];
            var from = _snapshot.StationById.GetValueOrDefault(first.IdStartStation)?.Name;
            var to = _snapshot.StationById.GetValueOrDefault(last.IdEndStation)?.Name;
            var color = RouteColors[(route.Id - 1) % RouteColors.Length];
            var title = from is null || to is null
                ? ""
                : $"Маршрут М-{route.Id:00} ({from} → {to})";
            if (title.Length > 0)
                items.Add(new RouteLegendItem($"М-{route.Id:00}", title, ToHex(color)));
        }
        RouteLegend = items;
    }

    private static string ToHex(Color c) => $"#{c.R:X2}{c.G:X2}{c.B:X2}";

    private void BuildMap()
    {
        var map = new Map { CRS = "EPSG:3857", BackColor = new Color(0xF1, 0xF5, 0xF9) };

        // Подложка OpenStreetMap (стандартная схематическая карта)
        map.Layers.Add(OpenStreetMap.CreateTileLayer("ZhdReis/1.0 (Avalonia client; railway section viewer)"));

        map.Layers.Add(BuildRailwaysLayer());
        map.Layers.Add(BuildRoutesLayer());
        map.Layers.Add(BuildStationsLayer());
        map.Layers.Add(BuildDepotsLayer());

        // Слой поездов: поверх всех линий, под станциями не рисуется
        _trainsLayer = new MemoryLayer("trains") { Features = new List<IFeature>() };
        map.Layers.Add(_trainsLayer);

        map.Navigator.ViewportChanged += (_, _) => UpdateScale(map);

        Map = map;

        // Начальный охват — весь участок
        var extent = MercatorExtent();
        if (extent is not null)
            map.Navigator.ZoomToBox(extent);
        UpdateScale(map);
    }

    /// <summary>Линии путей: все участки одинаковым тёмно-синим стилем.</summary>
    private MemoryLayer BuildRailwaysLayer()
    {
        var features = new List<IFeature>();
        foreach (var segment in _segments)
        {
            var a = _snapshot.StationById.GetValueOrDefault(segment.IdStartStation);
            var b = _snapshot.StationById.GetValueOrDefault(segment.IdEndStation);
            if (a is null || b is null || a.Latitude == 0 || b.Latitude == 0) continue;

            var p1 = SphericalMercator.FromLonLat(new MPoint(a.Longitude, a.Latitude));
            var p2 = SphericalMercator.FromLonLat(new MPoint(b.Longitude, b.Latitude));

            var feature = new GeometryFeature(new LineString(new[] { new Coordinate(p1.X, p1.Y), new Coordinate(p2.X, p2.Y) }));
            feature.Styles.Add(new VectorStyle
            {
                Line = new Pen(TrunkColor, 3.5),
            });
            features.Add(feature);
        }
        return new MemoryLayer("railways") { Features = features };
    }

    /// <summary>
    /// Маршруты: цепочка участков (route_segment_link, seq_number) рисуется
    /// одной полилинией своего цвета — так на карте видны сами МАРШРУТЫ,
    /// а не только отдельные участки. Подпись — код «М-01» у середины линии.
    /// </summary>
    private MemoryLayer BuildRoutesLayer()
    {
        var features = new List<IFeature>();
        foreach (var route in _snapshot.Routes.OrderBy(r => r.Id))
        {
            if (!_snapshot.SegmentsOfRoute.TryGetValue(route.Id, out var chain) || chain.Count < 2)
                continue;

            // точки цепочки: конец каждого участка = начало следующего
            var points = new List<MPoint>();
            foreach (var seg in chain)
            {
                var a = _snapshot.StationById.GetValueOrDefault(seg.IdStartStation);
                var b = _snapshot.StationById.GetValueOrDefault(seg.IdEndStation);
                if (a is null || b is null || a.Latitude == 0 || b.Latitude == 0)
                {
                    points.Clear();
                    break;
                }
                if (points.Count == 0)
                    points.Add(SphericalMercator.FromLonLat(new MPoint(a.Longitude, a.Latitude)));
                points.Add(SphericalMercator.FromLonLat(new MPoint(b.Longitude, b.Latitude)));
            }
            if (points.Count < 2)
                continue;

            var color = RouteColors[(route.Id - 1) % RouteColors.Length];
            var coords = points.Select(p => new Coordinate(p.X, p.Y)).ToArray();

            var line = new GeometryFeature(new LineString(coords));
            // белая подложка + цветная линия поверх — маршрут читается на подложке OSM
            line.Styles.Add(new VectorStyle { Line = new Pen(color, 2.5) });
            features.Add(line);

            // ярлык маршрута «М-01» в середине цепочки
            var mid = points[points.Count / 2];
            var label = new PointFeature(mid);
            label.Styles.Add(new LabelStyle
            {
                Text = $"М-{route.Id:00}",
                Font = new Font { Size = 10, Bold = true },
                ForeColor = color,
                Halo = new Pen(Color.White, 2),
                Offset = new Offset(0, -10),
            });
            features.Add(label);
        }
        return new MemoryLayer("routes") { Features = features };
    }

    /// <summary>Станции — белые квадраты с обводкой + подписи.</summary>
    private MemoryLayer BuildStationsLayer()
    {
        var features = new List<IFeature>();
        foreach (var station in _stations)
        {
            var point = SphericalMercator.FromLonLat(new MPoint(station.Longitude, station.Latitude));
            var isMajor = _trunkStationIds.Contains(station.Id);
            var feature = new PointFeature(point);

            var border = isMajor ? MajorStationBorder : MinorStationBorder;
            var size = isMajor ? 13.0 : 10.0;
            feature.Styles.Add(new SymbolStyle
            {
                SymbolType = SymbolType.Rectangle,
                UnitType = UnitType.Pixel,
                Fill = new Brush(Color.White),
                Outline = new Pen(border, isMajor ? 2.0 : 1.5),
                SymbolScale = size / 64.0,
            });
            feature.Styles.Add(new LabelStyle
            {
                Text = station.Name,
                Font = new Font { Size = isMajor ? 12 : 11, Bold = isMajor },
                ForeColor = LabelColor,
                Offset = new Offset(0, size / 2 + 6),
                MaxWidth = 150,
                WordWrap = LabelStyle.LineBreakMode.WordWrap,
            });
            features.Add(feature);
        }
        return new MemoryLayer("stations") { Features = features };
    }

    /// <summary>Депо — фиолетовые кружки над станцией, подпись курсивом.</summary>
    private MemoryLayer BuildDepotsLayer()
    {
        var features = new List<IFeature>();
        foreach (var depot in _snapshot.Depots)
        {
            var station = _snapshot.StationById.GetValueOrDefault(depot.IdStation);
            if (station is null || station.Latitude == 0) continue;

            var point = SphericalMercator.FromLonLat(new MPoint(station.Longitude, station.Latitude));
            var feature = new PointFeature(point);

            feature.Styles.Add(new SymbolStyle
            {
                SymbolType = SymbolType.Ellipse,
                UnitType = UnitType.Pixel,
                Fill = new Brush(DepotColor),
                Outline = new Pen(Color.White, 1.5),
                SymbolScale = 10.0 / 64.0,
                Offset = new Offset(0, -16),
            });
            feature.Styles.Add(new LabelStyle
            {
                Text = $"Депо {depot.Name}",
                Font = new Font { Size = 11, Italic = true },
                ForeColor = new Color(0x7C, 0x3A, 0xED),
                Offset = new Offset(26, -18),
                MaxWidth = 130,
                WordWrap = LabelStyle.LineBreakMode.WordWrap,
            });
            features.Add(feature);
        }
        return new MemoryLayer("depots") { Features = features };
    }

    /// <summary>
    /// Запросить позиции поездов у сервера и перерисовать слой.
    /// Каждый поезд — красный треугольник с подписью «С-001», стоящий
    /// ровно на той линии участка, где его вычислил сервер.
    /// </summary>
    private async Task RefreshTrainsAsync()
    {
        // Карта ещё не построена (или не построилась) — карточку не обновляем,
        // но и не роняем приложение: рано или поздно сервер ответит.
        if (_snapshot is null) return;
        try
        {
            var positions = await _api.GetTrainPositionsAsync();
            var rows = positions.Select(p => new TrainRowViewModel(p, _snapshot)).ToList();

            // карта ещё не построена (headless-тест) — просто обновить карточку
            Avalonia.Threading.Dispatcher.UIThread.Post(() =>
            {
                TrainRows = rows;
                TrainsSummary = positions.Count == 0
                    ? "поездов на линии нет"
                    : $"поездов на линии: {positions.Count}";
            });

            if (_trainsLayer is null) return;

            var features = new List<IFeature>();
            foreach (var p in positions)
            {
                var point = SphericalMercator.FromLonLat(new MPoint(p.Longitude, p.Latitude));
                var feature = new PointFeature(point);
                feature.Styles.Add(new SymbolStyle
                {
                    SymbolType = SymbolType.Triangle,
                    UnitType = UnitType.Pixel,
                    Fill = new Brush(TrainColor),
                    Outline = new Pen(Color.White, 1.5),
                    SymbolScale = 14.0 / 64.0,
                });
                feature.Styles.Add(new LabelStyle
                {
                    Text = $"С-{p.TrainId:000}",
                    Font = new Font { Size = 10, Bold = true },
                    ForeColor = TrainColor,
                    Offset = new Offset(0, -14),
                });
                features.Add(feature);
            }
            _trainsLayer.Features = features;
            _trainsLayer.DataHasChanged();
        }
        catch (Exception ex)
        {
            // фоновый сбой опроса: пишем в журнал как Info — окно само не открывается
            ErrorLog.Report(ex, "Слой «Поезда сейчас» (опрос каждые 5 с)", ErrorSeverity.Info);
        }
    }

    private MRect? MercatorExtent()
    {
        if (_stations.Count == 0) return null;
        var points = _stations
            .Select(s => SphericalMercator.FromLonLat(new MPoint(s.Longitude, s.Latitude)))
            .ToList();
        var rect = new MRect(
            points.Min(p => p.X), points.Min(p => p.Y),
            points.Max(p => p.X), points.Max(p => p.Y));
        return rect.Grow(60000); // отступ ~60 км по краям
    }

    [RelayCommand]
    private void ZoomIn() => Map?.Navigator.ZoomIn();

    [RelayCommand]
    private void ZoomOut() => Map?.Navigator.ZoomOut();

    private void UpdateScale(Map map)
    {
        var resolution = map.Navigator.Viewport.Resolution; // м на пиксель в EPSG:3857
        var denominator = resolution * PixelsPerMeter;
        Avalonia.Threading.Dispatcher.UIThread.Post(() =>
            ScaleText = $"Масштаб 1 : {GeoMath.Num(Math.Round(denominator / 100.0) * 100)}");
    }

    private void RebuildSegments()
    {
        IEnumerable<RouteSegment> query = _segments.OrderBy(s => s.Id);
        if (SegmentFilterIndex == 1)
            query = query.Where(s => _snapshot.IncidentsBySegment[s.Id].Any());
        SegmentRows = query.Select(s => new SegmentRowViewModel(s, _snapshot)).ToList();
    }

    /// <summary>Глобальный поиск: найти станцию по имени и показать её на карте.</summary>
    public void ApplySearch(string query)
    {
        if (Map is null || string.IsNullOrWhiteSpace(query)) return;
        var station = _stations.FirstOrDefault(s => s.Name.Contains(query, StringComparison.OrdinalIgnoreCase));
        if (station is null) return;
        var point = SphericalMercator.FromLonLat(new MPoint(station.Longitude, station.Latitude));
        Map.Navigator.CenterOnAndZoomTo(point, 350);
    }
}
