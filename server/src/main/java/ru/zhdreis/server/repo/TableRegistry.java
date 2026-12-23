package ru.zhdreis.server.repo;

import java.util.LinkedHashMap;
import java.util.Map;

/**
 * Реестр таблиц БД, доступных через REST: имя endpoint'а → таблица, PK,
 * допустимые поля вставки/обновления и их SQL-типы. Поля, не перечисленные
 * здесь (id, created_at, вычисляемые), сервером не принимаются.
 */
public final class TableRegistry {

    /** Описание одной таблицы. */
    public record Table(String endpoint, String table, String pk, boolean readOnly, Map<String, String> columns) {
    }

    private static final Map<String, Table> TABLES = new LinkedHashMap<>();

    private static Table reg(String endpoint, String table, String pk, Object... cols) {
        Map<String, String> columns = new LinkedHashMap<>();
        for (int i = 0; i < cols.length; i += 2) {
            columns.put((String) cols[i], (String) cols[i + 1]);
        }
        Table t = new Table(endpoint, table, pk, false, columns);
        TABLES.put(endpoint, t);
        return t;
    }

    /** Вариант для read-only таблиц: колонки перечислены, но запись запрещена. */
    private static Table regReadOnly(String endpoint, String table, String pk, String... cols) {
        Map<String, String> columns = new LinkedHashMap<>();
        for (int i = 0; i < cols.length; i += 2) {
            columns.put((String) cols[i], (String) cols[i + 1]);
        }
        Table t = new Table(endpoint, table, pk, true, columns);
        TABLES.put(endpoint, t);
        return t;
    }

    static {
        reg("stations", "stantion", "id",
                "name", "text",
                "tracks_count", "int",
                "track_length", "numeric",
                "is_equip_available", "bool",
                "latitude", "float",
                "longitude", "float");

        reg("depots", "depot", "id",
                "name", "text",
                "id_station", "int");

        reg("users", "\"user\"", "id",
                "login", "text",
                "password", "text",
                "role_code", "text");

        reg("locomotive-crews", "locomotive_crew", "id",
                "id_depot", "int",
                "work_experience", "int");

        reg("technical-crews", "technical_crew", "id",
                "specialization", "text",
                "qualification", "text",
                "id_depot", "int");

        reg("locomotives", "locomotive", "id",
                "serial_number", "text",
                "power", "int",
                "need_equip", "bool",
                "id_depot", "int");

        reg("wagons", "wagon", "id",
                "number", "text",
                "weight", "numeric",
                "length", "numeric");

        reg("trains", "train_composition", "id",
                "id_locomotive", "int",
                "id_locomotive_crew", "int");

        reg("route-segments", "route_segment", "id",
                "id_start_station", "int",
                "id_end_station", "int",
                "travel_time", "int");

        reg("routes", "route", "id",
                "id_planner", "int");

        // Связь «маршрут → участок»: у таблицы составной PK (id_route, seq_number),
        // поэтому endpoint только для чтения — карта клиента рисует по нему
        // цепочки участков каждого маршрута.
        regReadOnly("route-links", "route_segment_link", "id_route",
                "id_route", "int",
                "id_segment", "int",
                "seq_number", "int");

        reg("trips", "trip", "id",
                "id_route", "int",
                "id_train", "int",
                "start_datetime", "timestamptz",
                "end_datetime", "timestamptz");

        reg("incidents", "dispatch_request", "id",
                "name", "text",
                "description", "text",
                "solution_desc", "text",
                "id_trip", "int",
                "id_train", "int",
                "id_dispatcher", "int",
                "id_segment", "int",
                "created_at", "timestamptz");

        reg("user-roles", "user_role", "code",
                "name", "text");
    }

    /** Возвращает таблицу по имени endpoint'а или бросает 404. */
    public static Table require(String endpoint) {
        Table t = TABLES.get(endpoint);
        if (t == null)
            throw new NotFoundException("Неизвестный раздел: " + endpoint);
        return t;
    }

    /** Возвращает таблицу для записи или бросает 403, если она read-only. */
    public static Table requireWritable(String endpoint) {
        Table t = require(endpoint);
        if (t.readOnly())
            throw new UnsupportedOperationException(
                    "Раздел «" + endpoint + "» доступен только для чтения");
        return t;
    }

    private TableRegistry() {
    }
}
