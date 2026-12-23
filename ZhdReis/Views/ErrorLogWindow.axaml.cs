using System;
using Avalonia.Controls;
using Avalonia.Input;
using ZhdReis.Services;
using ZhdReis.ViewModels;

namespace ZhdReis.Views;

/// <summary>
/// ЕДИНОЕ окно вывода всех ошибок приложения. Открывается автоматически при
/// первом сбое (и по кнопке-колокольчику в шапке). Ошибки, которые раньше
/// «роняли» программу, теперь перенаправляются сюда и дублируются в errors.log.
/// </summary>
public partial class ErrorLogWindow : Window
{
    private static ErrorLogWindow? _open;

    public ErrorLogWindow()
    {
        InitializeComponent();
        DataContext = new ErrorLogViewModel(this);
        Activated += (_, _) => ErrorLog.MarkSeen();
    }

    /// <summary>Показать журнал; если окно уже открыто — вывести его на передний план.</summary>
    public static void ShowOrActivate()
    {
        if (_open is not null)
        {
            _open.Activate();
            return;
        }

        var window = new ErrorLogWindow();
        _open = window;
        window.Closed += (_, _) => _open = null;

        // владелец — главное окно, если оно есть (иначе окно входа и т.п.)
        if (Avalonia.Application.Current?.ApplicationLifetime
            is Avalonia.Controls.ApplicationLifetimes.IClassicDesktopStyleApplicationLifetime
            { MainWindow: { IsVisible: true } owner })
        {
            window.Show(owner);
        }
        else
        {
            window.Show();
        }
        window.Activate();
    }

    private void InitializeComponent()
    {
        Avalonia.Markup.Xaml.AvaloniaXamlLoader.Load(this);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
            Close();
        base.OnKeyDown(e);
    }
}
