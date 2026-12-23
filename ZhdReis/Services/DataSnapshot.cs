using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using ZhdReis.Models;

namespace ZhdReis.Services;

/// <summary>
/// Снимок всех данных, необходимый для вычисляемых колонок таблиц
/// (например, «депо станции» или «длина состава»). Перечитывается
/// при каждой загрузке страницы.
/// </summary>
public sealed class DataSnapshot
{
    public IReadOnlyList<Station> Stations { get; }
    public IReadOnlyList<Depot> Depots { get; }
    public IReadOnlyList<Locomotive> Locomotives { get; }
    public IReadOnlyList<Wagon> Wagons { get; }
    public IReadOnlyList<LocomotiveCrew> LocomotiveCrews { get; }
    public IReadOnlyList<TechnicalCrew> TechnicalCrews { get; }
    public IReadOnlyList<User> Users { get; }
    public IReadOnlyList<Route> Routes { get; }
    public IReadOnlyList<RouteSegment> Segments { get; }
    public IReadOnlyList<RouteLink> RouteLinks { get; }
    public IReadOnlyList<Train> Trains { get; }
    public IReadOnlyList<Trip> Trips { get; }
    public IReadOnlyList<Incident> Incidents { get; }
    /// <summary>Справочник ролей user_role — из него берём КОДЫ ролей для формы
    /// пользователя (PLANNER/DISPATCHER или планировщик/диспетчер).</summary>
    public IReadOnlyList<UserRole> Roles { get; }

    public IReadOnlyDictionary<int, Station> StationById { get; }
    public IReadOnlyDictionary<int, Depot> DepotById { get; }
    public IReadOnlyDictionary<int, Locomotive> LocomotiveById { get; }
    public IReadOnlyDictionary<int, Wagon> WagonById { get; }
    public IReadOnlyDictionary<int, LocomotiveCrew> CrewById { get; }
    public IReadOnlyDictionary<int, User> UserById { get; }
    public IReadOnlyDictionary<int, Route> RouteById { get; }
    public IReadOnlyDictionary<int, RouteSegment> SegmentById { get; }
    public IReadOnlyDictionary<int, Train> TrainById { get; }
    public IReadOnlyDictionary<int, Trip> TripById { get; }

    public ILookup<int, Depot> DepotsByStation { get; }
    public ILookup<int, Locomotive> LocomotivesByDepot { get; }
    public ILookup<int, Incident> IncidentsBySegment { get; }

    private IReadOnlyDictionary<string, UserRole> RoleByCode { get; }

    /// <summary>Участки конкретного маршрута по возрастанию seq_number.</summary>
    public IReadOnlyDictionary<int, IReadOnlyList<RouteSegment>> SegmentsOfRoute { get; }

    private DataSnapshot(
        IReadOnlyList<Station> stations, IReadOnlyList<Depot> depots, IReadOnlyList<Locomotive> locomotives,
        IReadOnlyList<Wagon> wagons, IReadOnlyList<LocomotiveCrew> crews, IReadOnlyList<TechnicalCrew> techCrews,
        IReadOnlyList<User> users, IReadOnlyList<Route> routes, IReadOnlyList<RouteSegment> segments,
        IReadOnlyList<RouteLink> routeLinks, IReadOnlyList<Train> trains, IReadOnlyList<Trip> trips,
        IReadOnlyList<Incident> incidents, IReadOnlyList<UserRole> roles)
    {
        Stations = stations;
        Depots = depots;
        Locomotives = locomotives;
        Wagons = wagons;
        LocomotiveCrews = crews;
        TechnicalCrews = techCrews;
        Users = users;
        Routes = routes;
        Segments = segments;
        RouteLinks = routeLinks;
        Trains = trains;
        Trips = trips;
        Incidents = incidents;
        Roles = roles;

        StationById = stations.ToDictionary(x => x.Id);
        DepotById = depots.ToDictionary(x => x.Id);
        LocomotiveById = locomotives.ToDictionary(x => x.Id);
        WagonById = wagons.ToDictionary(x => x.Id);
        CrewById = crews.ToDictionary(x => x.Id);
        UserById = users.ToDictionary(x => x.Id);
        RouteById = routes.ToDictionary(x => x.Id);
        SegmentById = segments.ToDictionary(x => x.Id);
        TrainById = trains.ToDictionary(x => x.Id);
        TripById = trips.ToDictionary(x => x.Id);
        RoleByCode = roles.ToDictionary(x => x.Code, StringComparer.OrdinalIgnoreCase);

        DepotsByStation = depots.ToLookup(x => x.IdStation);
        LocomotivesByDepot = locomotives.ToLookup(x => x.IdDepot);
        // у инцидента участок может быть пуст (NULL) — собираем их под ключом 0
        IncidentsBySegment = incidents.ToLookup(x => x.IdSegment ?? 0);

        // Цепочка участков маршрута (для отрисовки маршрутов на карте):
        // связки сортируются по seq_number и соединяются с участками.
        SegmentsOfRoute = routeLinks
            .OrderBy(l => l.IdRoute).ThenBy(l => l.SeqNumber)
            .GroupBy(l => l.IdRoute)
            .ToDictionary(
                g => g.Key,
                g => (IReadOnlyList<RouteSegment>)g
                    .Where(l => SegmentById.TryGetValue(l.IdSegment, out _))
                    .Select(l => SegmentById[l.IdSegment])
                    .ToList());
    }

    /// <summary>Планировщик ли пользователь — толерантно к кодам обеих учебных БД
    /// (PLANNER и «планировщик»), без учёта регистра.</summary>
    public bool IsPlanner(User u)
        => RoleMatches(u, "PLANNER", "планировщик");

    /// <summary>Диспетчер ли пользователь (DISPATCHER / «диспетчер»).</summary>
    public bool IsDispatcher(User u)
        => RoleMatches(u, "DISPATCHER", "диспетчер");

    private bool RoleMatches(User u, params string[] codes)
        => codes.Any(c => string.Equals(u.RoleCode, c, StringComparison.OrdinalIgnoreCase));

    /// <summary>Человекочитаемое имя роли из справочника user_role.</summary>
    public string RoleNameOf(User u, string fallback)
        => RoleByCode.TryGetValue(u.RoleCode, out var r) && !string.IsNullOrWhiteSpace(r.Name)
            ? r.Name
            : fallback;

    public static async Task<DataSnapshot> LoadAsync(IApiClient api)
    {
        // Все запросы стартуют параллельно — как настоящий клиент.
        var stations = api.GetStationsAsync();
        var depots = api.GetDepotsAsync();
        var locomotives = api.GetLocomotivesAsync();
        var wagons = api.GetWagonsAsync();
        var crews = api.GetLocomotiveCrewsAsync();
        var techCrews = api.GetTechnicalCrewsAsync();
        var users = api.GetUsersAsync();
        var routes = api.GetRoutesAsync();
        var segments = api.GetRouteSegmentsAsync();
        var routeLinks = api.GetRouteLinksAsync();
        var trains = api.GetTrainsAsync();
        var trips = api.GetTripsAsync();
        var incidents = api.GetIncidentsAsync();
        var roles = api.GetUserRolesAsync();
        await Task.WhenAll(stations, depots, locomotives, wagons, crews, techCrews, users, routes, segments, routeLinks, trains, trips, incidents, roles);
        return new DataSnapshot(
            stations.Result, depots.Result, locomotives.Result, wagons.Result, crews.Result, techCrews.Result,
            users.Result, routes.Result, segments.Result, routeLinks.Result, trains.Result, trips.Result, incidents.Result,
            roles.Result);
    }
}
