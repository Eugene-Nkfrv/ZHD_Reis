using System;

namespace ZhdReis.Models;

/// <summary>Базовый класс любой записи БД (счётчик 1-99999).</summary>
public abstract class EntityBase
{
    public int Id { get; set; }
}

/// <summary>Таблица 4 — Железнодорожная станция.
/// Координаты хранятся в БД (широта/долгота) — по ним строится карта
/// и моделируется движение поездов по участкам.</summary>
public class Station : EntityBase
{
    public string Name { get; set; } = "";
    public int TracksCount { get; set; }
    public double TrackLength { get; set; }
    public bool IsEquipAvailable { get; set; }
    public double Latitude { get; set; }
    public double Longitude { get; set; }
}

/// <summary>Таблица 5 — Депо.</summary>
public class Depot : EntityBase
{
    public string Name { get; set; } = "";
    public int IdStation { get; set; }
}

/// <summary>Таблица 6 — Локомотив (SerialNumber — заводской номер).</summary>
public class Locomotive : EntityBase
{
    public string SerialNumber { get; set; } = "";
    public int Power { get; set; }
    public bool NeedEquip { get; set; }
    public int IdDepot { get; set; }
}

/// <summary>Таблица 9 — Вагон (Number — номер вагона).</summary>
public class Wagon : EntityBase
{
    public string Number { get; set; } = "";
    public double Weight { get; set; }
    public double Length { get; set; }
}

/// <summary>Таблица 1 — Локомотивная бригада.</summary>
public class LocomotiveCrew : EntityBase
{
    public int IdDepot { get; set; }
    public int WorkExperience { get; set; }
}

/// <summary>Таблица 2 — Техническая бригада.</summary>
public class TechnicalCrew : EntityBase
{
    public string Specialization { get; set; } = "";
    public string Qualification { get; set; } = "";
    public int IdDepot { get; set; }
}

/// <summary>Таблица 3 — Пользователь.
/// Вход в приложение: логин и пароль проверяются сервером по таблице "user"
/// (сервер сравнивает SHA-256 введённого пароля с хешем в БД).
/// Роль — справочная строка (Планировщик/Диспетчер), НЕ роль PostgreSQL.
/// Пароль клиент отправляет ТОЛЬКО в виде SHA-256(hex) — так вход и работает.</summary>
public class User : EntityBase
{
    public string Login { get; set; } = "";
    public string RoleCode { get; set; } = "";
    public string RoleName { get; set; } = "";
    /// <summary>SHA-256 (hex, 64 символа) из БД; null — «не менять» при редактировании.</summary>
    public string? Password { get; set; }
}

/// <summary>Справочник ролей пользователей (таблица user_role: PLANNER/DISPATCHER
/// или планировщик/диспетчер — клиент поддерживает обе учебные схемы).</summary>
public class UserRole
{
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
}

/// <summary>Таблица 11 — Маршрут.</summary>
public class Route : EntityBase
{
    public int IdPlanner { get; set; }
    public DateTime CreatedAt { get; set; }
}

/// <summary>Таблица 13 — Связь «маршрут ↔ участок» (route_segment_link).
/// Составной ключ (id_route, seq_number); клиент читает связки, чтобы
/// рисовать на карте цепочку участков каждого маршрута.</summary>
public class RouteLink
{
    public int IdRoute { get; set; }
    public int IdSegment { get; set; }
    public int SeqNumber { get; set; }
}

/// <summary>Таблица 10 — Участок маршрута.</summary>
public class RouteSegment : EntityBase
{
    public int IdStartStation { get; set; }
    public int IdEndStation { get; set; }
    public int TravelTime { get; set; }
}

/// <summary>Таблица 7 — Состав (локомотив + бригада; вагоны — в composition_wagon).</summary>
public class Train : EntityBase
{
    public int IdLocomotive { get; set; }
    public int IdLocomotiveCrew { get; set; }
    /// <summary>Число вагонов в составе — сервер считает по composition_wagon.</summary>
    public int WagonsCount { get; set; }
}

/// <summary>Таблица 8 — Рейс.</summary>
public class Trip : EntityBase
{
    public int IdRoute { get; set; }
    public int IdTrain { get; set; }
    public DateTime StartDatetime { get; set; }
    public DateTime EndDatetime { get; set; }
}

/// <summary>Таблица 12 — Заявка диспетчера (инцидент).
/// id_trip / id_train / id_segment в БД ДОПУСКАЮТ NULL (CHECK требует
/// хотя бы одно из трёх), поэтому здесь nullable — иначе загрузка списка
/// падала на первой же записи с пустым полем.</summary>
public class Incident : EntityBase
{
    public string Name { get; set; } = "";
    public string Description { get; set; } = "";
    public string SolutionDesc { get; set; } = "";
    public int? IdTrip { get; set; }
    public int? IdTrain { get; set; }
    public int IdDispatcher { get; set; }
    public int? IdSegment { get; set; }
}

/// <summary>Позиция поезда от моделя моделирования (GET /api/simulation/trains):
/// на каком участке поезд находится и в какой точке прямо сейчас.</summary>
public class TrainPosition : EntityBase
{
    public int TripId { get; set; }
    public int TrainId { get; set; }
    public int RouteId { get; set; }
    public int SegmentId { get; set; }
    public int SegmentIdx { get; set; }
    public int FromId { get; set; }
    public int ToId { get; set; }
    public double Progress { get; set; }
    public double Latitude { get; set; }
    public double Longitude { get; set; }
    public string State { get; set; } = "";
}

/// <summary>Ответ сервера на вход: кто вошёл и его роль.</summary>
public class LoginResult
{
    public int Id { get; set; }
    public string Login { get; set; } = "";
    public string RoleCode { get; set; } = "";
    public string RoleName { get; set; } = "";
}
