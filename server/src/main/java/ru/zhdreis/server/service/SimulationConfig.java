package ru.zhdreis.server.service;

import org.springframework.scheduling.annotation.EnableScheduling;
import org.springframework.context.annotation.Configuration;

/** Включает @Scheduled-пересчёт позиций поездов. */
@Configuration
@EnableScheduling
public class SimulationConfig {
}
