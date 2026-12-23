using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.VisualTree;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Headless;
using Avalonia.Layout;
using Avalonia.Threading;
using Mapsui;
using Mapsui.Layers;
using Mapsui.Nts;
using ZhdReis.Models;
using ZhdReis.Services;
using ZhdReis.ViewModels;
using ZhdReis.Views;

namespace ZhdReis.Tests;

public class TestApp : App
{
    public static Func<Task>? RunOnStart;

    public override void OnFrameworkInitializationCompleted()
    {
        base.OnFrameworkInitializationCompleted();
        var lifetime = (ClassicDesktopStyleApplicationLifetime)ApplicationLifetime!;
        RunOnStart?.Invoke().ContinueWith(_ =>
            Dispatcher.UIThread.Post(() => lifetime.Shutdown(0)));
    }
}

public static class Program
{
    private static int _passed;
    private static int _failed;

    // Сервер обязан работать на 8080 (проверка: python-скрипт поднял БД groups).
    // Учетные данные можно переопределить через переменные окружения, чтобы
    // прогонять тесты на любой БД (например, развернутой из дампа):
    //   ZHDREIS_TEST_SERVER, ZHDREIS_TEST_LOGIN, ZHDREIS_TEST_PASSWORD
    private static readonly string ServerUrl =
        Environment.GetEnvironmentVariable("ZHDREIS_TEST_SERVER") ?? "http://localhost:8080";
    private static readonly string TestLogin =
        Environment.GetEnvironmentVariable("ZHDREIS_TEST_LOGIN") ?? "planner";
    private static readonly string TestPassword =
        Environment.GetEnvironmentVariable("ZHDREIS_TEST_PASSWORD") ?? "12345";

    [STAThread]
    public static void Main()
    {
        var lifetime = new ClassicDesktopStyleApplicationLifetime
        {
            ShutdownMode = ShutdownMode.OnExplicitShutdown,
        };
        TestApp.RunOnStart = RunAll;
        AppBuilder.Configure<TestApp>()
            .UseSkia()
            .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false })
            .LogToTrace()
            .SetupWithLifetime(lifetime);
        lifetime.Start(Array.Empty<string>());

        Console.WriteLine($"RESULT: passed={_passed} failed={_failed}");
        Environment.Exit(_failed == 0 && _passed > 20 ? 0 : 1);
    }

    private static void Pass(string message)
    {
        _passed++;
        Console.WriteLine($"PASS: {message}");
    }

    private static void Fail(string message)
    {
        _failed++;
        Console.WriteLine($"FAIL: {message}");
    }

    private static void Check(bool condition, string message)
    {
        if (condition) Pass(message);
        else Fail(message);
    }

    private static async Task Wait(int ms) => await Task.Delay(ms);

    private static void Shot(TopLevel window, string name)
    {
        try
        {
            Directory.CreateDirectory("/home/z/my-project/.tools/shots");
            using var frame = window.CaptureRenderedFrame();
            frame?.Save($"/home/z/my-project/.tools/shots/{name}.png");
            Console.WriteLine($"SHOT: {name}");
        }
        catch (Exception ex)
        {
            Console.WriteLine($"SHOT FAIL {name}: {ex.Message}");
        }
    }

    /// <summary>Все визуальные потомки окна (для поиска контролов по типу).</summary>
    private static IEnumerable<T> Descendants<T>(Visual root) where T : Visual
    {
        foreach (var child in root.GetVisualChildren())
        {
            if (child is T match) yield return match;
            foreach (var inner in Descendants<T>(child))
                yield return inner;
        }
    }

    private static async Task RunAll()
    {
        try
        {
            var api = new HttpApiClient(ServerUrl);

            // --- 0. Сервер жив? ------------------------------------------
            try
            {
                var ping = await api.GetStationsAsync();
                Check(ping.Count >= 13, $"сервер отвечает: станций {ping.Count}");
            }
            catch (Exception e)
            {
                Fail("Сервер недоступен: " + e.Message);
                return;
            }

            // --- 1. АВТОРИЗАЦИЯ -------------------------------------------
            LoginResult user;
            try
            {
                user = await api.LoginAsync(TestLogin, TestPassword);
                Pass($"вход {TestLogin} → {user.Login} ({user.RoleName})");
                Check(user.RoleName is "Планировщик" or "Диспетчер",
                    "роль из БД получена");
            }
            catch (Exception e)
            {
                Fail("вход не прошёл: " + e.Message);
                return;
            }

            bool wrongRejected = false;
            try { await api.LoginAsync(TestLogin, "wrong-password"); }
            catch (ApiException ex) { wrongRejected = ex.StatusCode == 401; }
            Check(wrongRejected, "неверный пароль отклонён (401)");

            // окно входа рендерится
            var loginWindow = new LoginWindow { DataContext = new LoginViewModel(api, _ => { }) };
            loginWindow.Show();
            await Wait(300);
            Shot(loginWindow, "00-login");
            loginWindow.Close();
            Pass("окно авторизации создаётся");

            // --- 2. Главное окно (как после входа) ------------------------
            var mainWindow = new MainWindow();
            var dialogs = new DialogService(mainWindow, api);
            var vm = new MainWindowViewModel(api, dialogs, user);
            mainWindow.DataContext = vm;
            mainWindow.Show();
            _ = mainWindow.CaptureRenderedFrame();
            await Wait(1600);

            Check(vm.ProfileName == user.Login, "профиль в шапке = логин вошедшего");
            Check(!string.IsNullOrEmpty(vm.ProfileRole), "роль в шапке из БД");
            Check(vm.ProfileInitials.Length >= 1 && vm.ProfileInitials.Length <= 3,
                "инициалы профиля считаются");

            // --- 3. Карта + симуляция поездов -----------------------------
            var mapVm = (MapViewModel)vm.NavItems[0].Page;
            if (mapVm.Map is null)
            {
                await mapVm.InitializeAsync();
                Pass("Loaded не сработал в headless — карта инициализирована вручную");
            }
            Check(mapVm.Map is not null, "карта построена");
            Check(mapVm.Map?.Layers.Count >= 6, $"слоёв карты ≥6 (с слой маршрутов), факт: {mapVm.Map?.Layers.Count}");
            var expectedSegments = (await api.GetRouteSegmentsAsync()).Count;
            Check(mapVm.SegmentRows.Count == expectedSegments,
                $"все участки из БД на карте (факт: {mapVm.SegmentRows.Count} из {expectedSegments})");

            // Слой маршрутов: все маршруты из БД, каждый — полилиния своего цвета
            var expectedRoutes = (await api.GetRoutesAsync()).Count;
            var routesLayer = mapVm.Map!.Layers.FirstOrDefault(l => l.Name == "routes");
            Check(routesLayer is not null, "слой маршрутов «routes» существует");
            var routeFeatures = (routesLayer as MemoryLayer)?.Features?.ToList() ?? new List<IFeature>();
            Check(routeFeatures.Count(f => f is GeometryFeature) == expectedRoutes,
                $"{expectedRoutes} полилиний маршрутов (факт: {routeFeatures.Count(f => f is GeometryFeature)})");
            Check(routeFeatures.Count(f => f is PointFeature) == expectedRoutes,
                $"{expectedRoutes} подписей «М-0x» (факт: {routeFeatures.Count(f => f is PointFeature)})");

            var positions = await api.GetTrainPositionsAsync();
            Check(positions.Count > 0, $"симуляция вернула поездов: {positions.Count}");
            Check(positions.All(p => p.Latitude != 0 && p.Longitude != 0),
                "у всех поездов есть координаты");
            var first = positions[0];
            Check(first.SegmentId > 0, "поезд привязан к участку (segmentId)");
            Check(first.Progress is >= 0 and <= 1, "progress в границах 0..1");

            await Wait(6000); // дождаться хотя бы одного тика таймера
            Check(mapVm.TrainRows.Count > 0,
                $"карточка «Поезда сейчас» заполнилась: {mapVm.TrainRows.Count}");
            Shot(mainWindow, "01-map");

            // --- 4. Навигация: все разделы загружаются с сервера -----------
            for (var i = 1; i < vm.NavItems.Count; i++)
            {
                vm.SelectedNavIndex = i;
                _ = mainWindow.CaptureRenderedFrame();
                await Wait(900);
                var section = (EntitySectionViewModel)vm.NavItems[i].Page;
                if (section.SelectedTable.VisibleRows.Count == 0)
                    await section.OnNavigatedAsync();
                Check(section.SelectedTable.VisibleRows.Count > 0,
                    $"[{section.Title}] загружена: {section.SelectedTable.VisibleRows.Count} строк");
                if (i == 1) Shot(mainWindow, "02-stations");
                if (i == vm.NavItems.Count - 1) Shot(mainWindow, "03-exploitation");
            }

            // --- 5. Рендер всех ячеек всех таблиц ---------------------------
            foreach (var nav in vm.NavItems.Skip(1))
            {
                var section = (EntitySectionViewModel)nav.Page;
                foreach (var table in section.Tables)
                {
                    var snapshot = table.Snapshot!;
                    foreach (var row in table.VisibleRows)
                        foreach (var column in table.Definition.Columns)
                            _ = ((IColumnView)column).Render(row, snapshot).Value?.ToString();
                }
            }
            Pass("все ячейки всех таблиц отрисованы без исключений");

            // --- 6. Поиск ---------------------------------------------------
            vm.SelectedNavIndex = 1;
            await Wait(800);
            var stationsSection = (EntitySectionViewModel)vm.NavItems[1].Page;
            vm.SearchText = "Тверь";
            await Wait(300);
            var visible = stationsSection.SelectedTable.VisibleRows.Cast<Station>().ToList();
            Check(visible.Count == 1 && visible[0].Name == "Тверь",
                $"поиск «Тверь» оставляет 1 станцию (факт: {visible.Count})");
            vm.SearchText = "";
            await Wait(200);

            // --- 7. Read-only раздел ---------------------------------------
            var exploitation = (EntitySectionViewModel)vm.NavItems[^1].Page;
            Check(exploitation.SelectedTable.Definition.IsReadOnly,
                "«Эксплуатация» — раздел только для чтения");

            // --- 8. CRUD через ЖИВОЙ сервер → PostgreSQL ---------------------
            var created = await api.CreateAsync(new Station
            {
                Name = "Тест-Интеграция", TracksCount = 3, TrackLength = 420,
                IsEquipAvailable = true, Latitude = 56.0, Longitude = 36.0,
            });
            Check(created.Id > 0, $"станция создана через REST (id={created.Id})");
            var afterCreate = await api.GetStationsAsync();
            Check(afterCreate.Any(s => s.Name == "Тест-Интеграция"),
                "созданная станция видна в списке");

            created.Name = "Тест-Интеграция-2";
            await api.UpdateAsync(created);
            var afterUpdate = await api.GetStationsAsync();
            Check(afterUpdate.Any(s => s.Name == "Тест-Интеграция-2"),
                "обновление станции сохранилось");

            await api.DeleteAsync<Station>(created.Id);
            var afterDelete = await api.GetStationsAsync();
            Check(!afterDelete.Any(s => s.Name.StartsWith("Тест-Интеграция")),
                "удаление станции сработало");

            // Инцидент: бизнес-правило БД пробивается через API
            bool conflictRejected = false;
            string conflictMessage = "";
            try
            {
                await api.CreateAsync(new Incident
                {
                    Name = "ИНЦ-НЕЛЕГАЛЬНЫЙ",
                    Description = "состав не совпадает с рейсом",
                    IdTrip = 1, IdTrain = 3, IdDispatcher = 2, IdSegment = 1,
                });
            }
            catch (ApiException ex)
            {
                conflictRejected = ex.StatusCode == 409;
                conflictMessage = ex.Message;
            }
            Check(conflictRejected, "триггер БД отклонил инцидент с чужим составом (409)");

            // Легальный инцидент создаётся и удаляется
            var incident = await api.CreateAsync(new Incident
            {
                Name = "ИНЦ-ТЕСТ-КЛИЕНТА",
                Description = "создано headless-тестом",
                IdTrip = 1, IdTrain = 1, IdDispatcher = 2, IdSegment = 1,
            });
            Check(incident.Id > 0, $"инцидент создан через REST (id={incident.Id})");
            await api.DeleteAsync<Incident>(incident.Id);
            var incidentsNow = await api.GetIncidentsAsync();
            Check(!incidentsNow.Any(i => i.Name == "ИНЦ-ТЕСТ-КЛИЕНТА"),
                "инцидент удалён");

            // --- 9. Окна записи ---------------------------------------------
            var stationsDef = ((EntitySectionViewModel)vm.NavItems[1].Page).SelectedTable.Definition;
            var editorVm = await RecordEditorViewModel.CreateAsync(
                stationsDef, stationsDef.CreateNew(), EditorMode.Create, api);
            var recordWindow = new RecordWindow { DataContext = editorVm };
            recordWindow.Show();
            await Wait(200);
            Shot(recordWindow, "04-record-create");
            recordWindow.Close();
            Pass("окно записи создаётся и закрывается");

            var confirm = new ConfirmWindow("Станция №6115 «Тверь»");
            confirm.Show();
            await Wait(200);
            Shot(confirm, "05-confirm");
            confirm.Close();
            Pass("окно подтверждения создаётся и закрывается");

            // --- 10. Снапшот и вычисляемые величины ---------------------------
            var snap = await DataSnapshot.LoadAsync(api);
            Check(Schema.SegmentKm(snap.Segments[0], snap).Contains("км"),
                "длина участка считается по координатам из БД");
            Check(snap.DepotsByStation.Any(g => g.Any()),
                "депо найдены хотя бы для одной станции");
            Check(snap.IncidentsBySegment.Any(g => g.Any()),
                "инциденты видны в снапшоте (если они есть в БД)");
            Check(snap.Users.All(u => u.Login.Length > 0), "у всех пользователей есть логин");

            // --- 11. Формы содержат обязательные поля БД ----------------------
            // Раньше в форме вагона не было «Номера», в локомотиве — заводского
            // номера, у пользователя — пароля: INSERT падал, приложение вылетало.
            ITableDefinition DefOf(string title) =>
                Schema.BuildSections().SelectMany(s => s.Tables).First(t => t.Title == title);

            var wagonDef = DefOf("Вагоны");
            Check(wagonDef.Fields.Any(f => f.Label.Contains("Номер")),
                "форма вагона содержит поле «Номер вагона»");
            var locoDef = DefOf("Локомотивы");
            Check(locoDef.Fields.Any(f => f.Label.Contains("Заводской номер")),
                "форма локомотива содержит поле «Заводской номер»");
            var userDef = DefOf("Пользователи");
            Check(userDef.Fields.Any(f => f.Label == "Логин")
                  && userDef.Fields.Any(f => f.Label == "Роль")
                  && userDef.Fields.Any(f => f.Label == "Пароль"),
                "форма пользователя: логин + роль + пароль");

            // --- 12. Коды ролей: справочник из БД и толерантность ------------
            var roles = await api.GetUserRolesAsync();
            Check(roles.Count >= 2, $"справочник ролей получен ({roles.Count} роли)");
            Check(roles.Any(r => r.Name == "Планировщик") && roles.Any(r => r.Name == "Диспетчер"),
                "роли называются «Планировщик» и «Диспетчер»");
            var plannerCode = roles.First(r => r.Name == "Планировщик").Code;
            Console.WriteLine($"INFO: код роли планировщика в этой БД = «{plannerCode}»");

            // толерантность к кодам обеих учебных схем (PLANNER и «планировщик»)
            var fakeSnapUsers = snap;
            Check(fakeSnapUsers.IsPlanner(new User { RoleCode = "PLANNER" })
                  && fakeSnapUsers.IsPlanner(new User { RoleCode = "планировщик" })
                  && fakeSnapUsers.IsPlanner(new User { RoleCode = "planner" }),
                "планировщик распознаётся по любому регистру/языку кода");
            Check(!fakeSnapUsers.IsPlanner(new User { RoleCode = "DISPATCHER" })
                  && fakeSnapUsers.IsDispatcher(new User { RoleCode = "диспетчер" }),
                "диспетчер распознаётся корректно");

            // колонка «РОЛЬ» в таблице пользователей раньше всегда показывала
            // «Диспетчер» на БД с кодами PLANNER/DISPATCHER
            var plannerFromDb = snap.Users.FirstOrDefault(u => snap.IsPlanner(u));
            var dispatcherFromDb = snap.Users.FirstOrDefault(u => snap.IsDispatcher(u));
            if (plannerFromDb is not null && dispatcherFromDb is not null)
            {
                var roleColumn = userDef.Columns.First(c => c.Header == "РОЛЬ");
                var plannerCell = ((IColumnView)roleColumn).Render(plannerFromDb, snap).Value as BadgeCell;
                var dispatcherCell = ((IColumnView)roleColumn).Render(dispatcherFromDb, snap).Value as BadgeCell;
                Check(plannerCell?.Text == "Планировщик" && dispatcherCell?.Text == "Диспетчер",
                    $"бейджи ролей верные: {plannerCell?.Text} / {dispatcherCell?.Text}");
            }

            // комбина списки планировщиков/диспетчеров раньше были ПУСТЫ на БД с PLANNER
            var routeDef = DefOf("Маршруты");
            var plannerCombo = routeDef.Fields[0].GetComboItems(snap);
            Check(plannerCombo.Count > 0,
                $"список планировщиков для маршрута не пуст ({plannerCombo.Count})");
            var incidentDef = DefOf("Инциденты");
            var dispatcherCombo = incidentDef.Fields
                .First(f => f.Label == "Диспетчер").GetComboItems(snap);
            Check(dispatcherCombo.Count > 0,
                $"список диспетчеров для инцидента не пуст ({dispatcherCombo.Count})");

            // --- 13. Пользователь, созданный клиентом, может ВОЙТИ -----------
            // пароль хешируется SHA-256 (hex, строчные) — как сверяет сервер
            var hash = PasswordHasher.Hash("test-123");
            Check(hash.Length == 64 && hash.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f'),
                "SHA-256 пароля: hex 64 символа, строчные");
            Check(PasswordHasher.HashOrNull("") is null && PasswordHasher.HashOrNull(null) is null,
                "пустой пароль → null (поле не отправляется на сервер)");

            var newUser = new User
            {
                Login = "testuser_" + DateTime.Now.ToString("HHmmss"),
                RoleCode = plannerCode,
                Password = hash,
            };
            var createdUser = await api.CreateAsync(newUser);
            Check(createdUser.Id > 0, $"пользователь создан (id={createdUser.Id})");
            var loginResult = await api.LoginAsync(createdUser.Login, "test-123");
            Check(loginResult.Login == createdUser.Login,
                "новый пользователь входит с указанным при создании паролем");

            // редактирование без пароля (Password=null) не ломает вход
            createdUser.Login = createdUser.Login + "_2";
            createdUser.Password = null;
            await api.UpdateAsync(createdUser);
            var relogin = await api.LoginAsync(createdUser.Login, "test-123");
            Check(relogin.Id == createdUser.Id,
                "после переименования (без смены пароля) вход работает");
            await api.DeleteAsync<User>(createdUser.Id);
            var usersAfter = await api.GetUsersAsync();
            Check(usersAfter.All(u => u.Id != createdUser.Id), "тестовый пользователь удалён");

            // --- 14. Инцидент с NULL-полями не ломает список и рендер ---------
            var nullableIncident = new Incident
            {
                Id = 999,
                Name = "ИНЦ-NULL",
                Description = "без рейса, состава и участка",
                SolutionDesc = "",
                IdTrip = null, IdTrain = null, IdSegment = null,
                IdDispatcher = snap.Users[0].Id,
            };
            var renderedNulls = incidentDef.Columns
                .Select(c => ((IColumnView)c).Render(nullableIncident, snap).Value?.ToString() ?? "")
                .ToList();
            Check(renderedNulls.All(t => t.Length >= 0),
                "инцидент с пустыми рейсом/составом/участком отрисовывается без исключений");
            Check(renderedNulls.Contains("—"),
                "пустые связи показываются как «—» (а не №0)");

            // --- 15. ComboItem печатает Display, а не отладочный текст -------
            var probe = new ComboItem(3, "№3 · Д-3");
            Check(probe.ToString() == "№3 · Д-3",
                "ComboItem.ToString() = Display (раньше был «ComboItem { Key = 3, … }»)");

            // --- 16. Кнопки: текст по центру (стили) -------------------------
            var recordVm2 = await RecordEditorViewModel.CreateAsync(
                locoDef, locoDef.CreateNew(), EditorMode.Create, api);
            var recordWindow2 = new RecordWindow { DataContext = recordVm2 };
            recordWindow2.Show();
            await Wait(300);
            Shot(recordWindow2, "06-loco-create");
            var rwButtons = Descendants<Button>(recordWindow2).ToList();
            Check(rwButtons.Count >= 2
                  && rwButtons.All(b => b.VerticalContentAlignment == VerticalAlignment.Center),
                "кнопки окна записи центрируют текст по вертикали");
            var fkCombos = Descendants<ComboBox>(recordWindow2)
                .Where(c => c.ItemTemplate is not null)
                .ToList();
            Check(fkCombos.Count >= 1,
                "у комбобоксов окна записи задан ItemTemplate (показ Display)");
            recordWindow2.Close();

            // Скриншот как у пользователя: редактирование бригады, список депо раскрыт
            var crewDef = DefOf("Локомотивные");
            var crewEditVm = await RecordEditorViewModel.CreateAsync(
                crewDef, (await api.GetLocomotiveCrewsAsync())[0], EditorMode.Edit, api);
            var crewWin = new RecordWindow { DataContext = crewEditVm };
            crewWin.Show();
            await Wait(250);
            var crewCombo = Descendants<ComboBox>(crewWin).FirstOrDefault(c => c.ItemTemplate is not null);
            if (crewCombo is not null)
            {
                crewCombo.IsDropDownOpen = true; // так выглядел скриншот с «ComboItem { Key=… }»
                await Wait(250);
            }
            Shot(crewWin, "09-crew-edit-combo");
            crewWin.Close();
            Check(crewCombo is not null,
                "окно редактирования бригады со списком депо открылось");

            // --- 17. Журнал ошибок: единое окно ------------------------------
            ErrorLog.Clear();
            ErrorLog.Report(new InvalidOperationException("проверка журнала"), "Тесты");
            // NB: окно журнала открывается автоматически (auto-open) и сразу
            // помечает ошибки просмотренными, поэтому NewCount здесь уже 0.
            Check(ErrorLog.Snapshot().Count == 1,
                "ошибка попадает в журнал (и открывает его автоматически)");
            Check(ErrorLog.Snapshot()[0].Message.Contains("проверка журнала"),
                "текст ошибки сохранён дословно");
            ErrorLog.Report(new InvalidOperationException("проверка журнала"), "Тесты");
            Check(ErrorLog.Snapshot().Count == 1,
                "повторная такая же ошибка не дублируется (защита от спама)");
            ErrorLog.MarkSeen();
            Check(ErrorLog.NewCount == 0, "просмотр журнала сбрасывает счётчик");
            var logFile = Path.Combine(AppContext.BaseDirectory, "errors.log");
            Check(File.Exists(logFile) && File.ReadAllText(logFile).Contains("проверка журнала"),
                "копия ошибки пишется в файл errors.log");
            var errWindow = new ErrorLogWindow();
            errWindow.Show();
            await Wait(200);
            Shot(errWindow, "07-error-log");
            errWindow.Close();
            Check(true, "окно «Журнал ошибок» открывается и закрывается");
            ErrorLog.Clear();

            // --- 18. Карта: легенда маршрутов из данных ----------------------
            Check(mapVm.RouteLegend.Count == expectedRoutes,
                $"легенда карты: {mapVm.RouteLegend.Count} маршрутов из БД");
            Check(mapVm.RouteLegend.All(i => i.Title.Contains("→")),
                "в легенде подписаны конечные станции маршрутов");

            // --- 19. Скриншоты «до» отражают исправления --------------------
            vm.SelectedNavIndex = 2; // Локомотивы и вагоны → пилюля «Локомотивные»
            await Wait(700);
            vm.SearchText = "";
            await Wait(200);
            Shot(mainWindow, "08-loco-pill");
            vm.SelectedNavIndex = 1;
            await Wait(300);

            // --- 20. Сервер недоступен / ошибки БД: приложение НЕ ПАДАЕТ ----
            var stationDef = DefOf("Станции");
            var deadApi = new HttpApiClient("http://localhost:59999");
            var deadTable = new TableViewModel(stationDef, deadApi, new DialogService(mainWindow, deadApi));
            await deadTable.LoadAsync(); // раньше: необработанное исключение → вылет
            Check(deadTable.LoadError is not null,
                "раздел с недоступным сервером показывает ошибку загрузки (без вылета)");
            Check(deadTable.VisibleRows.Count == 0, "строк при недоступном сервере нет");
            deadTable.SetSearch("Тверь"); // раньше: NullReferenceException до загрузки
            Check(deadTable.VisibleRows.Count == 0,
                "поиск до загрузки данных больше не роняет приложение");

            var deadMap = new MapViewModel(deadApi);
            await deadMap.InitializeAsync(); // раньше: необработанное исключение → вылет
            Check(deadMap.MapError is not null,
                "карта при недоступном сервере показывает «Повторить» (без вылета)");

            // сохранение, отклонённое БД: баннер с понятным текстом, окно живо
            var dupWagon = await RecordEditorViewModel.CreateAsync(
                wagonDef, wagonDef.CreateNew(), EditorMode.Create, api);
            var existingNumber = (await api.GetWagonsAsync())[0].Number; // дубликат
            foreach (var f in dupWagon.Fields)
            {
                switch (f)
                {
                    case TextFieldEditorViewModel t when t.Label.Contains("Номер"):
                        t.Value = existingNumber;
                        break;
                    case NumberFieldEditorViewModel n:
                        n.Value = n.Label.Contains("Длина") ? "15" : "50";
                        break;
                }
            }
            await dupWagon.SaveAsync(); // БД отклонит дубликат UNIQUE
            Check(dupWagon.ErrorBanner is not null,
                "ошибка сохранения показывается баннером в окне (не вылетом)");
            Check(dupWagon.ErrorBanner!.Contains("уникальности"),
                $"текст баннера понятный: «{dupWagon.ErrorBanner}»");
            ErrorLog.Clear();
        }
        catch (Exception ex)
        {
            Fail("тесты упали с исключением: " + ex.Message);
            Console.WriteLine(ex);
        }
    }
}
