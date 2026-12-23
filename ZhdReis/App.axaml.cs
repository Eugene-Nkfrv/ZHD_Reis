using System;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using ZhdReis.Models;
using ZhdReis.Services;
using ZhdReis.ViewModels;
using ZhdReis.Views;

namespace ZhdReis;

public class App : Application
{
    /// <summary>URL сервера; переопределяется аргументом командной строки --server=URL.</summary>
    public static string ServerUrl { get; private set; } = "http://localhost:8080";

    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        InstallGlobalErrorHandlers();

        // --server=http://host:port в аргументах запуска
        var args = (ApplicationLifetime as ClassicDesktopStyleApplicationLifetime)?.Args
                   ?? Array.Empty<string>();
        foreach (var arg in args)
            if (arg.StartsWith("--server=", StringComparison.Ordinal))
                ServerUrl = arg["--server=".Length..];

        // Данные теперь приходят ТОЛЬКО с сервера (Spring Boot + PostgreSQL).
        var api = new HttpApiClient(ServerUrl);

        if (ApplicationLifetime is ClassicDesktopStyleApplicationLifetime desktop)
        {
            // Сначала — окно входа; главное окно открывается после успешного логина.
            var login = new LoginWindow { DataContext = new LoginViewModel(api, OnLoggedIn) };
            desktop.MainWindow = login;
            login.Show();
        }

        base.OnFrameworkInitializationCompleted();
    }

    /// <summary>
    /// Страховка на случай исключения, которое не поймали конкретные экраны:
    /// оно попадёт в журнал ошибок и errors.log, а не исчезнет бесследно.
    /// </summary>
    private static void InstallGlobalErrorHandlers()
    {
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
        {
            if (e.ExceptionObject is Exception ex)
                ErrorLog.Report(ex, "Необработанное исключение (поток UI)", ErrorSeverity.Error);
        };
        TaskScheduler.UnobservedTaskException += (_, e) =>
        {
            ErrorLog.Report(e.Exception, "Необработанное исключение фоновой задачи", ErrorSeverity.Error);
            e.SetObserved(); // не ронять процесс из-за «забытого» await
        };

        // Ошибка пользовательского действия → единое окно журнала открывается само.
        ErrorLog.Changed += () =>
        {
            if (ErrorLog.NewCount > 0 && ErrorLog.LastSeverity == ErrorSeverity.Error)
                ErrorLogWindow.ShowOrActivate();
        };
    }

    /// <summary>Открывает главное окно с данными вошедшего пользователя.</summary>
    private void OnLoggedIn(LoginResult user)
    {
        if (ApplicationLifetime is not ClassicDesktopStyleApplicationLifetime desktop) return;

        var api = new HttpApiClient(ServerUrl);
        var mainWindow = new MainWindow();
        var dialogs = new DialogService(mainWindow, api);
        mainWindow.DataContext = new MainWindowViewModel(api, dialogs, user);
        desktop.MainWindow = mainWindow;
        mainWindow.Show();

        // закрыть окно входа (оно больше не нужно)
        foreach (var window in desktop.Windows)
            if (window is LoginWindow)
                window.Close();
    }
}
