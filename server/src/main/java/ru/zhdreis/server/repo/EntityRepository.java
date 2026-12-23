package ru.zhdreis.server.repo;

import org.springframework.jdbc.core.JdbcTemplate;
import org.springframework.jdbc.core.RowMapper;
import org.springframework.jdbc.support.GeneratedKeyHolder;
import org.springframework.jdbc.support.KeyHolder;
import org.springframework.stereotype.Repository;

import java.sql.PreparedStatement;
import java.sql.SQLException;
import java.time.OffsetDateTime;
import java.time.format.DateTimeFormatter;
import java.util.*;

/**
 * Универсальная таблица-репозиторий: список/создание/изменение/удаление для
 * любой таблицы из TableRegistry. SQL собирается динамически, значения
 * параметров приводятся к типам PostgreSQL по описанию колонок.
 */
@Repository
public class EntityRepository {

    private static final DateTimeFormatter TS_FORMAT =
            DateTimeFormatter.ISO_OFFSET_DATE_TIME;

    private final JdbcTemplate jdbc;

    public EntityRepository(JdbcTemplate jdbc) {
        this.jdbc = jdbc;
    }

    /* ─────────────────────────── ЧТЕНИЕ ─────────────────────────── */

    public List<Map<String, Object>> findAll(TableRegistry.Table t) {
        String sql = "SELECT * FROM " + t.table() + " ORDER BY " + t.pk();
        RowMapper<Map<String, Object>> mapper = (rs, i) -> {
            Map<String, Object> row = new LinkedHashMap<>();
            int n = rs.getMetaData().getColumnCount();
            for (int c = 1; c <= n; c++) {
                String label = rs.getMetaData().getColumnLabel(c);
                Object value = rs.getObject(c);
                if (value instanceof OffsetDateTime odt)
                    value = odt.format(TS_FORMAT); // клиенты ждут строку ISO-8601
                // API отдаёт camelCase (спецификация API.md): track_length → trackLength
                row.put(toCamel(label), value);
            }
            return row;
        };
        return jdbc.query(sql, mapper);
    }

    /** snake_case → camelCase: track_length → trackLength. */
    private static String toCamel(String s) {
        StringBuilder sb = new StringBuilder();
        for (String part : s.split("_")) {
            if (sb.isEmpty()) sb.append(part);
            else sb.append(Character.toUpperCase(part.charAt(0))).append(part.substring(1));
        }
        return sb.toString();
    }

    public Optional<Map<String, Object>> findById(TableRegistry.Table t, int id) {
        return findAll(t).stream()
                .filter(r -> Integer.valueOf(id).equals(((Number) r.get(t.pk())).intValue()))
                .findFirst();
    }

    /* ─────────────────────────── ВСТАВКА ─────────────────────────── */

    public Map<String, Object> insert(TableRegistry.Table t, Map<String, Object> body) {
        // принимаем только известные колонки; id, created_at и прочее сервер не пишет
        Map<String, Object> accepted = accepted(t, body);

        if (accepted.isEmpty())
            throw new IllegalArgumentException("Пустой запрос: нет допустимых полей");

        String columns = String.join(", ", accepted.keySet());
        String placeholders = String.join(", ",
                Collections.nCopies(accepted.size(), "?"));
        String sql = "INSERT INTO " + t.table() + " (" + columns + ") VALUES (" + placeholders + ")";

        KeyHolder keys = new GeneratedKeyHolder();
        jdbc.update(con -> {
            // NB: statement нельзя закрывать в try-with-resources — Spring
            // читает generated keys ПОСЛЕ выполнения и закрывает его сам.
            PreparedStatement ps = con.prepareStatement(sql, new String[]{t.pk()});
            bind(ps, t, accepted);
            return ps;
        }, keys);

        // PostgreSQL может вернуть сгенерированной всю строку целиком, а не
        // только PK — достаём id аккуратно, независимо от формы ответа.
        int newId = extractId(keys, t);
        if (newId > 0)
            return findById(t, newId).orElseGet(() -> {
                Map<String, Object> m = new LinkedHashMap<>(accepted);
                m.put(t.pk(), newId);
                return m;
            });
        // PK не сгенерирован (например, user_role с ключом code) — вернуть вход
        return new LinkedHashMap<>(body);
    }

    /** Вытаскивает числовой PK из KeyHolder в любой форме. */
    private static int extractId(KeyHolder keys, TableRegistry.Table t) {
        Number n = keys.getKey();
        if (n != null) return n.intValue();
        Map<String, Object> map = keys.getKeys();
        if (map != null) {
            Object v = map.get(t.pk());
            if (v == null) v = map.get(t.pk().toUpperCase());
            if (v instanceof Number num) return num.intValue();
        }
        return -1;
    }

    /* ────────────────────────── ИЗМЕНЕНИЕ ────────────────────────── */

    public Map<String, Object> update(TableRegistry.Table t, int id, Map<String, Object> body) {
        Map<String, Object> accepted = accepted(t, body);
        if (accepted.isEmpty())
            throw new IllegalArgumentException("Пустой запрос: нет допустимых полей");

        String set = String.join(", ",
                accepted.keySet().stream().map(c -> c + " = ?").toList());
        jdbc.update(con -> {
            PreparedStatement ps = con.prepareStatement(
                    "UPDATE " + t.table() + " SET " + set + " WHERE " + t.pk() + " = ?");
            bind(ps, t, accepted);
            ps.setInt(accepted.size() + 1, id);
            return ps;
        });
        return findById(t, id)
                .orElseThrow(() -> new NotFoundException(
                        "Запись " + t.endpoint() + " №" + id + " не найдена"));
    }

    /* ────────────────────────── УДАЛЕНИЕ ────────────────────────── */

    public void delete(TableRegistry.Table t, int id) {
        int n = jdbc.update("DELETE FROM " + t.table() + " WHERE " + t.pk() + " = ?", id);
        if (n == 0)
            throw new NotFoundException("Запись " + t.endpoint() + " №" + id + " не найдена");
    }

    /* ──────────────────────── ВСПОМОГАТЕЛЬНОЕ ──────────────────────── */

    /** Оставляет только колонки таблицы, известные серверу. */
    private Map<String, Object> accepted(TableRegistry.Table t, Map<String, Object> body) {
        Map<String, Object> out = new LinkedHashMap<>();
        for (Map.Entry<String, String> col : t.columns().entrySet()) {
            Object value = valueFor(body, col.getKey());
            if (value != null)
                out.put(col.getKey(), value);
        }
        return out;
    }

    /** Достаёт значение поля, толерантно к разным регистрам (camelCase/snake_case). */
    private static Object valueFor(Map<String, Object> body, String column) {
        if (body.containsKey(column))
            return body.get(column);
        // camelCase → snake_case: idStation → id_station
        String camel = snakeToCamel(column);
        for (Map.Entry<String, Object> e : body.entrySet()) {
            if (e.getKey().equalsIgnoreCase(column) || e.getKey().equalsIgnoreCase(camel))
                return e.getValue();
        }
        return null;
    }

    private static String snakeToCamel(String s) {
        StringBuilder sb = new StringBuilder();
        for (String part : s.split("_")) {
            if (sb.isEmpty()) sb.append(part);
            else sb.append(Character.toUpperCase(part.charAt(0))).append(part.substring(1));
        }
        return sb.toString();
    }

    /** Приводит значения к типам колонок и вписывает их в PreparedStatement. */
    private void bind(PreparedStatement ps, TableRegistry.Table t,
                      Map<String, Object> values) throws java.sql.SQLException {
        int i = 1;
        for (Map.Entry<String, Object> e : values.entrySet()) {
            String type = t.columns().get(e.getKey());
            Object v = e.getValue();
            try {
                switch (type) {
                    case "int" -> ps.setInt(i, ((Number) v).intValue());
                    case "numeric" -> ps.setBigDecimal(i, new java.math.BigDecimal(v.toString()));
                    case "float" -> ps.setDouble(i, ((Number) v).doubleValue());
                    case "bool" -> ps.setBoolean(i, toBoolean(v));
                    case "timestamptz" -> ps.setObject(i, parseTs(v.toString()));
                    default -> ps.setString(i, v.toString()); // text
                }
            } catch (NumberFormatException | ClassCastException ex) {
                throw new IllegalArgumentException(
                        "Поле " + e.getKey() + ": ожидался " + type + ", получено «" + v + "»");
            }
            i++;
        }
    }

    private static boolean toBoolean(Object v) {
        if (v instanceof Boolean b) return b;
        if (v instanceof Number n) return n.intValue() != 0;
        return Boolean.parseBoolean(v.toString());
    }

    /** ISO-8601 / «2026-12-22 06:40» → OffsetDateTime (зона из строки или +03). */
    private static OffsetDateTime parseTs(String s) {
        String v = s.trim();
        try {
            return OffsetDateTime.parse(v, TS_FORMAT);
        } catch (Exception ignored) {
            // без зоны — считаем московским временем (демо-данные в +03)
            return OffsetDateTime.parse(v + "+03:00");
        }
    }
}
