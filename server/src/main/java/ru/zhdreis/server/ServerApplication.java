package ru.zhdreis.server;

import org.springframework.boot.SpringApplication;
import org.springframework.boot.autoconfigure.SpringBootApplication;
import org.springframework.boot.context.properties.ConfigurationPropertiesScan;

/**
 * Точка входа серверной части АИС «ЖДРейс».
 * Все данные хранятся ТОЛЬКО в PostgreSQL (БД groups): сервер не держит
 * никакого собственного состояния, каждый запрос читает/пишет БД.
 */
@SpringBootApplication
@ConfigurationPropertiesScan
public class ServerApplication {
    public static void main(String[] args) {
        SpringApplication.run(ServerApplication.class, args);
    }
}
