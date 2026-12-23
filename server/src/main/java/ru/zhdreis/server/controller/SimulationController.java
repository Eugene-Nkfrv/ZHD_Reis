package ru.zhdreis.server.controller;

import org.springframework.web.bind.annotation.GetMapping;
import org.springframework.web.bind.annotation.RequestMapping;
import org.springframework.web.bind.annotation.RestController;

import java.util.List;

import ru.zhdreis.server.service.RailwaySimulationService;
import ru.zhdreis.server.service.TrainPosition;
import java.util.Map;

/**
 * GET /api/simulation/trains — снимок позиций всех поездов прямо сейчас:
 * на каком участке (segmentId), между какими станциями и в какой точке
 * (latitude/longitude). Клиент рисует поезда на карте поверх линий ЖД.
 */
@RestController
@RequestMapping("/api/simulation")
public class SimulationController {

    private final RailwaySimulationService simulation;

    public SimulationController(RailwaySimulationService simulation) {
        this.simulation = simulation;
    }

    @GetMapping("/trains")
    public Map<String, Object> trains() {
        List<TrainPosition> positions = simulation.snapshot();
        return Map.of("serverTime", java.time.OffsetDateTime.now().toString(),
                "trains", positions);
    }
}
