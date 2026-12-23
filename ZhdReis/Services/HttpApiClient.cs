using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.Tasks;
using ZhdReis.Models;

namespace ZhdReis.Services;

/// <summary>Ошибка от сервера: код HTTP + сообщение из JSON {"message": "..."}.</summary>
public class ApiException : Exception
{
    public int StatusCode { get; }
    public ApiException(int statusCode, string message) : base(message) => StatusCode = statusCode;
}

/// <summary>
/// Реальный клиент сервера: HTTP + JSON по спецификации API.md.
/// Больше НИКАКИХ встроенных данных — всё, что видит пользователь,
/// приходит из PostgreSQL через Spring Boot сервер.
/// </summary>
public sealed class HttpApiClient : IApiClient
{
    // Имена endpoint'ов — по одному на таблицу БД (см. API.md).
    private static readonly Dictionary<Type, string> Endpoints = new()
    {
        [typeof(Station)] = "stations",
        [typeof(Depot)] = "depots",
        [typeof(Locomotive)] = "locomotives",
        [typeof(Wagon)] = "wagons",
        [typeof(LocomotiveCrew)] = "locomotive-crews",
        [typeof(TechnicalCrew)] = "technical-crews",
        [typeof(User)] = "users",
        [typeof(Route)] = "routes",
        [typeof(RouteSegment)] = "route-segments",
        [typeof(Train)] = "trains",
        [typeof(Trip)] = "trips",
        [typeof(Incident)] = "incidents",
    };

    private static readonly JsonSerializerOptions JsonOpts = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        // Сервер отдаёт camelCase (trackLength, idStation) — как в API.md.
        // Приём camelCase на стороне C# даёт JsonSerializerDefaults.Web.
    };

    private readonly HttpClient _http;

    public string BaseUrl { get; }

    public HttpApiClient(string baseUrl = "http://localhost:8080")
    {
        BaseUrl = baseUrl.TrimEnd('/');
        // Явный таймаут: раньше использовался системный (100 секунд) — при
        // зависшем сервере пользователь полторы минуты смотрел на «загрузку»,
        // а форма могла «вылететь» из-за отменённых задач.
        _http = new HttpClient { BaseAddress = new Uri(BaseUrl + "/"), Timeout = TimeSpan.FromSeconds(20) };
    }

    // ─────────────────────────── ВХОД ───────────────────────────

    public async Task<LoginResult> LoginAsync(string login, string password)
    {
        var body = JsonSerializer.Serialize(new { login, password }, JsonOpts);
        using var response = await _http.PostAsync("api/auth/login",
            new StringContent(body, Encoding.UTF8, "application/json"));
        await EnsureSuccess(response);
        return await response.Content.ReadFromJsonAsync<LoginResult>(JsonOpts)
               ?? throw new ApiException(500, "Пустой ответ сервера");
    }

    // ─────────────────────────── СИМУЛЯЦИЯ ───────────────────────────

    public async Task<IReadOnlyList<TrainPosition>> GetTrainPositionsAsync()
    {
        var root = await GetAsync<SimulationRoot>("api/simulation/trains");
        return root?.Trains ?? new List<TrainPosition>();
    }

    private sealed record SimulationRoot(string ServerTime, List<TrainPosition> Trains);

    // ─────────────────────────── ЧТЕНИЕ ───────────────────────────

    public Task<IReadOnlyList<Station>> GetStationsAsync() => ListAsync<Station>();
    public Task<IReadOnlyList<Depot>> GetDepotsAsync() => ListAsync<Depot>();
    public Task<IReadOnlyList<Locomotive>> GetLocomotivesAsync() => ListAsync<Locomotive>();
    public Task<IReadOnlyList<Wagon>> GetWagonsAsync() => ListAsync<Wagon>();
    public Task<IReadOnlyList<LocomotiveCrew>> GetLocomotiveCrewsAsync() => ListAsync<LocomotiveCrew>();
    public Task<IReadOnlyList<TechnicalCrew>> GetTechnicalCrewsAsync() => ListAsync<TechnicalCrew>();
    public Task<IReadOnlyList<User>> GetUsersAsync() => ListAsync<User>();
    public Task<IReadOnlyList<Route>> GetRoutesAsync() => ListAsync<Route>();
    public Task<IReadOnlyList<RouteSegment>> GetRouteSegmentsAsync() => ListAsync<RouteSegment>();

    /// <summary>Связки «маршрут → участок»: таблица без числового PK,
    /// поэтому читается отдельным GET-методом без CRUD-обёртки.</summary>
    public async Task<IReadOnlyList<RouteLink>> GetRouteLinksAsync()
        => await GetAsync<List<RouteLink>>("api/route-links") ?? new List<RouteLink>();

    /// <summary>Справочник ролей (user_role): только GET — коды и названия ролей.</summary>
    public async Task<IReadOnlyList<UserRole>> GetUserRolesAsync()
        => await GetAsync<List<UserRole>>("api/user-roles") ?? new List<UserRole>();
    public Task<IReadOnlyList<Train>> GetTrainsAsync() => ListAsync<Train>();
    public Task<IReadOnlyList<Trip>> GetTripsAsync() => ListAsync<Trip>();
    public Task<IReadOnlyList<Incident>> GetIncidentsAsync() => ListAsync<Incident>();

    private async Task<IReadOnlyList<T>> ListAsync<T>() where T : EntityBase
        => await GetAsync<List<T>>($"api/{Endpoints[typeof(T)]}") ?? new List<T>();

    private async Task<T?> GetAsync<T>(string url)
    {
        using var response = await _http.GetAsync(url);
        await EnsureSuccess(response);
        return await response.Content.ReadFromJsonAsync<T>(JsonOpts);
    }

    // ─────────────────────────── ИЗМЕНЕНИЕ ───────────────────────────

    public async Task<T> CreateAsync<T>(T entity) where T : EntityBase
    {
        var url = $"api/{Endpoints[typeof(T)]}";
        using var response = await _http.PostAsync(url,
            Serialize(entity));
        await EnsureSuccess(response);
        return await response.Content.ReadFromJsonAsync<T>(JsonOpts)
               ?? entity;
    }

    public async Task UpdateAsync<T>(T entity) where T : EntityBase
    {
        var url = $"api/{Endpoints[typeof(T)]}/{entity.Id}";
        using var response = await _http.PutAsync(url, Serialize(entity));
        await EnsureSuccess(response);
    }

    public async Task DeleteAsync<T>(int id) where T : EntityBase
    {
        var url = $"api/{Endpoints[typeof(T)]}/{id}";
        using var response = await _http.DeleteAsync(url);
        await EnsureSuccess(response);
    }

    // ─────────────────────────── СЛУЖЕБНОЕ ───────────────────────────

    private static StringContent Serialize<T>(T entity)
        => new(JsonSerializer.Serialize(entity, JsonOpts), Encoding.UTF8, "application/json");

    /// <summary>Не-2xx → ApiException с текстом от сервера (обычно от PostgreSQL).</summary>
    private static async Task EnsureSuccess(HttpResponseMessage response)
    {
        if (response.IsSuccessStatusCode) return;
        string message;
        var raw = "";
        try
        {
            raw = await response.Content.ReadAsStringAsync();
            using var doc = JsonDocument.Parse(raw);
            message = doc.RootElement.TryGetProperty("message", out var m) ? m.GetString()! : "";
        }
        catch
        {
            message = "";
        }
        if (string.IsNullOrWhiteSpace(message))
            message = string.IsNullOrWhiteSpace(raw)
                ? $"HTTP {(int)response.StatusCode}: {response.ReasonPhrase}"
                : $"HTTP {(int)response.StatusCode}: {raw.Trim()}";
        throw new ApiException((int)response.StatusCode, message);
    }
}
