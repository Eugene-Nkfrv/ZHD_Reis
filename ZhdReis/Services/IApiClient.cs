using System.Collections.Generic;
using System.Threading.Tasks;
using ZhdReis.Models;

namespace ZhdReis.Services;

/// <summary>
/// Контракт доступа к данным. Реализуется HttpApiClient'ом, который ходит
/// REST-запросами к Spring Boot серверу; сервер читает и пишет PostgreSQL.
/// Все данные приложения живут только в базе.
/// </summary>
public interface IApiClient
{
    /// <summary>Базовый URL сервера, например http://localhost:8080.</summary>
    string BaseUrl { get; }

    /// <summary>Вход по логину/паролю. Бросает ApiException при неверной паре.</summary>
    Task<LoginResult> LoginAsync(string login, string password);

    // Чтение
    Task<IReadOnlyList<Station>> GetStationsAsync();
    Task<IReadOnlyList<Depot>> GetDepotsAsync();
    Task<IReadOnlyList<Locomotive>> GetLocomotivesAsync();
    Task<IReadOnlyList<Wagon>> GetWagonsAsync();
    Task<IReadOnlyList<LocomotiveCrew>> GetLocomotiveCrewsAsync();
    Task<IReadOnlyList<TechnicalCrew>> GetTechnicalCrewsAsync();
    Task<IReadOnlyList<User>> GetUsersAsync();
    Task<IReadOnlyList<Route>> GetRoutesAsync();
    Task<IReadOnlyList<RouteSegment>> GetRouteSegmentsAsync();
    /// <summary>Связки «маршрут → участок» (read-only): цепочки для отрисовки маршрутов на карте.</summary>
    Task<IReadOnlyList<RouteLink>> GetRouteLinksAsync();
    /// <summary>Справочник ролей (user_role): коды ролей для формы пользователя.</summary>
    Task<IReadOnlyList<UserRole>> GetUserRolesAsync();
    Task<IReadOnlyList<Train>> GetTrainsAsync();
    Task<IReadOnlyList<Trip>> GetTripsAsync();
    Task<IReadOnlyList<Incident>> GetIncidentsAsync();

    /// <summary>Снимок позиций поездов от серверного модуля моделирования.</summary>
    Task<IReadOnlyList<TrainPosition>> GetTrainPositionsAsync();

    // Создание / изменение / удаление (CRUD)
    Task<T> CreateAsync<T>(T entity) where T : EntityBase;
    Task UpdateAsync<T>(T entity) where T : EntityBase;
    Task DeleteAsync<T>(int id) where T : EntityBase;
}
