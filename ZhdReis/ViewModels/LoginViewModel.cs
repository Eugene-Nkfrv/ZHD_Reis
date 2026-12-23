using System;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ZhdReis.Models;
using ZhdReis.Services;

namespace ZhdReis.ViewModels;

/// <summary>
/// Страница авторизации: логин и пароль отправляются на сервер
/// (POST /api/auth/login), сервер сверяет их с таблицей "user" в БД.
/// При успехе открывается главное окно с именем вошедшего в профиле.
/// </summary>
public partial class LoginViewModel : ViewModelBase
{
    private readonly IApiClient _api;
    private readonly Action<LoginResult> _onSuccess;

    public LoginViewModel(IApiClient api, Action<LoginResult> onSuccess)
    {
        _api = api;
        _onSuccess = onSuccess;
    }

    [ObservableProperty]
    private string _login = "";

    [ObservableProperty]
    private string _password = "";

    [ObservableProperty]
    private string? _error;

    [ObservableProperty]
    private bool _isBusy;

    /// <summary>Пока вход не выполнен, поле пароля в фокусе после ошибок.</summary>
    public bool CanLogin => !IsBusy;

    [RelayCommand(CanExecute = nameof(CanLogin))]
    private async Task LoginAsync()
    {
        if (IsBusy) return;
        Error = null;

        if (string.IsNullOrWhiteSpace(Login) || string.IsNullOrEmpty(Password))
        {
            Error = "Введите логин и пароль";
            return;
        }

        try
        {
            IsBusy = true;
            LoginCommand.NotifyCanExecuteChanged();
            var result = await _api.LoginAsync(Login.Trim(), Password);
            _onSuccess(result);
        }
        catch (ApiException e)
        {
            Error = e.StatusCode == 401
                ? "Неверный логин или пароль"
                : $"Сервер недоступен или ответил ошибкой: {e.Message}";
        }
        catch (Exception e)
        {
            // соединение не установлено и т.п.: текст виден под формой, а детали — в журнале
            Error = "Не удалось подключиться к серверу";
            ErrorLog.Report(e, "Окно входа", ErrorSeverity.Info);
        }
        finally
        {
            IsBusy = false;
            LoginCommand.NotifyCanExecuteChanged();
        }
    }
}
