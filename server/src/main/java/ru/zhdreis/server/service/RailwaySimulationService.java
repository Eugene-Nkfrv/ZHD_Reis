package ru.zhdreis.server.service;

import org.springframework.jdbc.core.JdbcTemplate;
import org.springframework.scheduling.annotation.Scheduled;
import org.springframework.stereotype.Service;

import java.time.OffsetDateTime;
import java.util.ArrayList;
import java.util.HashMap;
import java.util.List;
import java.util.Map;

/**
 * Модуль моделирования железной дороги — самый простой способ показать,
 * где поезда находятся прямо сейчас.
 *
 * Как работает: никаких отдельных таблиц и потоков — берём из БД расписание
 * (trip + порядок участков маршрута + координаты станций) и для текущего
 * момента времени вычисляем позицию каждого поезда:
 *
 *   1. Рейс идёт по маршруту: участки идут один за другим, у каждого своё
 *      travel_time (минуты из route_segment). Ровно по этому расписанию
 *      поезд «едет»: время рейса делится между участками.
 *   2. Для текущих часов:минут находим, какой участок идёт сейчас и какая
 *      доля участка пройдена (progress 0..1).
 *   3. География: позиция = линейная интерполяция координат станций
 *      начала/конца участка: lat = latA + (latB - latA) * progress.
 *
 * Результат: точка на том самом участке ЖД, где поезд и должен быть,
 * если бы он ехал строго по расписанию. GET /api/simulation/trains —
 * и клиент рисует поезда на карте поверх линий участков.
 */
@Service
public class RailwaySimulationService {

    private final JdbcTemplate jdbc;

    /** Кэш последнего расчёта: GET не пересчитывает, читает готовый снимок. */
    private volatile List<TrainPosition> lastSnapshot = List.of();

    public RailwaySimulationService(JdbcTemplate jdbc) {
        this.jdbc = jdbc;
    }

    /** Рейс из расписания. */
    record TripRow(int tripId, int trainId, int routeId,
                   OffsetDateTime start, OffsetDateTime end) {
    }

    /** Один «плечевой» участок рейса с географией станций. */
    record LegRow(int tripId, int seq, int segmentId,
                  int fromId, int toId, int minutes,
                  double fromLat, double fromLon,
                  double toLat, double toLon) {
    }

    /**
     * Пересчёт позиций. Планировщик вызывает метод раз в несколько секунд
     * (railway.simulation-refresh-ms), все GET читают готовый снимок.
     */
    @Scheduled(fixedDelayString = "${railway.simulation-refresh-ms:5000}")
    public void refresh() {
        try {
            lastSnapshot = computeSnapshot(OffsetDateTime.now());
        } catch (Exception e) {
            // БД может быть недоступна при старте до накатки скрипта —
            // моделирование просто продолжит попытки в следующий тик.
        }
    }

    /** Снимок позиций всех поездов (для контроллера). */
    public List<TrainPosition> snapshot() {
        return lastSnapshot;
    }

    /** Собственно моделирование: чистая функция от момента времени. */
    List<TrainPosition> computeSnapshot(OffsetDateTime now) {
        List<TripRow> trips = jdbc.query(
                """
                SELECT t.id, t.id_train, t.id_route,
                       t.start_datetime, t.end_datetime
                  FROM trip t
                 ORDER BY t.id
                """,
                (rs, i) -> new TripRow(rs.getInt("id"), rs.getInt("id_train"),
                        rs.getInt("id_route"),
                        rs.getObject("start_datetime", OffsetDateTime.class),
                        rs.getObject("end_datetime", OffsetDateTime.class)));

        if (trips.isEmpty()) return List.of();

        List<LegRow> legs = jdbc.query(
                """
                SELECT t.id AS trip_id, l.seq_number, l.id_segment,
                       sa.id AS from_id, sa.latitude AS from_lat, sa.longitude AS from_lon,
                       sb.id AS to_id,   sb.latitude AS to_lat,   sb.longitude AS to_lon,
                       s.travel_time
                  FROM trip t
                  JOIN route_segment_link l ON l.id_route = t.id_route
                  JOIN route_segment s ON s.id = l.id_segment
                  JOIN stantion sa      ON sa.id = s.id_start_station
                  JOIN stantion sb      ON sb.id = s.id_end_station
                 ORDER BY t.id, l.seq_number
                """,
                (rs, i) -> new LegRow(rs.getInt("trip_id"), rs.getInt("seq_number"),
                        rs.getInt("id_segment"),
                        rs.getInt("from_id"), rs.getInt("to_id"),
                        rs.getInt("travel_time"),
                        rs.getDouble("from_lat"), rs.getDouble("from_lon"),
                        rs.getDouble("to_lat"), rs.getDouble("to_lon")));

        Map<Integer, List<LegRow>> legsByTrip = new HashMap<>();
        for (LegRow leg : legs)
            legsByTrip.computeIfAbsent(leg.tripId(), k -> new ArrayList<>()).add(leg);

        List<TrainPosition> out = new ArrayList<>();
        for (TripRow trip : trips) {
            List<LegRow> path = legsByTrip.getOrDefault(trip.tripId(), List.of());
            if (path.isEmpty()) continue;

            // Демо-расписание датировано конкретным днём; чтобы поезда были
            // «живые» всегда, окно рейса виртуально повторяется каждые 24 часа.
            OffsetDateTime start = mapDate(trip.start(), now);
            OffsetDateTime end = mapDate(trip.end(), now);
            int totalMinutes = path.stream().mapToInt(LegRow::minutes).sum();

            if (now.isBefore(start)) {
                LegRow first = path.get(0);
                out.add(new TrainPosition(trip.tripId(), trip.trainId(), trip.routeId(),
                        first.segmentId(), 1, first.fromId(), first.toId(),
                        0.0, first.fromLat(), first.fromLon(), "at_start"));
                continue;
            }
            if (!now.isBefore(end)) {
                LegRow last = path.get(path.size() - 1);
                out.add(new TrainPosition(trip.tripId(), trip.trainId(), trip.routeId(),
                        last.segmentId(), path.size(), last.fromId(), last.toId(),
                        1.0, last.toLat(), last.toLon(), "finished"));
                continue;
            }

            // Поезд в пути: сколько минут прошло от старта
            long elapsed = java.time.Duration.between(start, now).toMinutes();
            long budget = 0;
            int idx = 0;
            double progress = 0.0;
            String state = "en_route";
            LegRow current = path.get(0);

            for (int i = 0; i < path.size(); i++) {
                LegRow leg = path.get(i);
                if (elapsed < budget + leg.minutes()) {
                    current = leg;
                    idx = i + 1;
                    progress = (elapsed - budget) / (double) leg.minutes();
                    break;
                }
                budget += leg.minutes();
                if (i == path.size() - 1) { // прошло больше суммарного времени участков
                    current = leg;
                    idx = path.size();
                    progress = 1.0;
                    state = "at_end";
                }
            }

            // Если фактическая длительность рейса (end-start) отличается от
            // суммы travel_time участков — сжимаем/растягиваем модель по окно рейса
            long tripMinutes = java.time.Duration.between(start, end).toMinutes();
            if (tripMinutes > 0 && totalMinutes != tripMinutes) {
                double scale = (double) totalMinutes / tripMinutes;
                progress = Math.min(1.0, Math.max(0.0, progress * scale));
            }

            double lat = current.fromLat() + (current.toLat() - current.fromLat()) * progress;
            double lon = current.fromLon() + (current.toLon() - current.fromLon()) * progress;
            out.add(new TrainPosition(trip.tripId(), trip.trainId(), trip.routeId(),
                    current.segmentId(), idx, current.fromId(), current.toId(),
                    Math.round(progress * 1000.0) / 1000.0, lat, lon, state));
        }
        return out;
    }

    /** Сдвигает окно рейса на ближайшие сутки, содержащие now (повтор каждые 24 ч). */
    private static OffsetDateTime mapDate(OffsetDateTime tripTime, OffsetDateTime now) {
        long days = java.time.Duration.between(tripTime, now).toDays();
        OffsetDateTime shifted = tripTime.plusDays(days);
        if (shifted.plusDays(1).isBefore(now))
            shifted = shifted.plusDays(1);
        return shifted;
    }
}
