# ЖДРейс — АИС планирования железнодорожных перевозок

Полный стек учебного проекта: **PostgreSQL → Spring Boot сервер → Avalonia клиент**.

```
┌──────────────┐   REST/JSON    ┌──────────────┐   JDBC    ┌──────────────┐
│  ZhdReis     │ ─────────────► │  server      │ ────────► │  PostgreSQL  │
│  (Avalonia)  │ ◄───────────── │ (Spring Boot)│ ◄──────── │  БД groups   │
└──────────────┘                └──────────────┘           └──────────────┘
```

---

## Структура

```
ZhdReis/
├── create_course_table.sql    # DDL+данные БД groups (БЕЗ ролей PostgreSQL)
├── fix_db_123123123.sql       # доводка БД из своего pg_dump-дампа до формата сервера
├── server/                    # Spring Boot (Java 21, порт 8080)
│   └── src/main/java/ru/zhdreis/server/
│       ├── controller/        # REST: EntityController, AuthController,
│       │                      # SimulationController, обработчики ошибок
│       ├── repo/              # доступ к данным: EntityRepository (JDBC),
│       │                      # TableRegistry (описание таблиц БД)
│       ├── service/           # бизнес-логика: RailwaySimulationService
│       │                      # (моделирование ЖД: позиции поездов)
│       └── config/            # CORS
├── ZhdReis/                   # Avalonia клиент
│   ├── Models/Entities.cs     # 15 сущностей + TrainPosition/LoginResult
│   ├── Services/HttpApiClient.cs  # единственный источник данных
│   ├── Services/ErrorLog.cs   # единый журнал ошибок (+ errors.log)
│   ├── ViewModels/LoginViewModel.cs
│   ├── Views/LoginWindow.axaml     # страница авторизации
│   ├── Views/ErrorLogWindow.axaml # единое окно всех ошибок
│   └── ViewModels/MapViewModel.cs  # карта + слой поездов из симуляции
├── ZhdReis.Tests/             # headless-тесты (76)
└── README.md /

## Версии

| Компонент | Версия |
|---|---|
| Avalonia | 11.3.24 (+ Mapsui 5.3.0) |
| .NET | 10 |
| Spring Boot | 3.4.5 (Java 21) |
| PostgreSQL | 14+ (проверено на 16.2) |
| PostgreSQL JDBC | 42.7.x |
```
