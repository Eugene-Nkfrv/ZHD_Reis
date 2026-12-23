package ru.zhdreis.server.service;

/**
 * Позиция поезда в конкретный момент времени (результат моделирования).
 *
 * @param tripId     рейс
 * @param trainId    состав
 * @param routeId    маршрут
 * @param segmentId  участок, на котором поезд сейчас находится
 * @param segmentIdx номер участка по порядку следования (1..N)
 * @param fromId     станция отправления текущего участка
 * @param toId       станция прибытия текущего участка
 * @param progress   доля пройденного пути по участку, 0..1
 * @param latitude   текущая широта (линейная интерполяция между станциями)
 * @param longitude  текущая долгота
 * @param state      "en_route" | "at_start" | "at_end" | "finished"
 */
public record TrainPosition(
        int tripId,
        int trainId,
        int routeId,
        int segmentId,
        int segmentIdx,
        int fromId,
        int toId,
        double progress,
        double latitude,
        double longitude,
        String state) {
}
