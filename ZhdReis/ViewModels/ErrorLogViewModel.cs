using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ZhdReis.Services;

namespace ZhdReis.ViewModels;

/// <summary>Строка журнала ошибок с вычисляемыми полями отображения.</summary>
public sealed class ErrorRow
{
    public ErrorRow(ErrorEntry e)
    {
        TimeText = e.Time.ToString("HH:mm:ss");
        IsError = e.Severity == ErrorSeverity.Error;
        Headline = $"[{e.Kind}]";
        Message = e.Message;
        Context = e.Context;
    }

    public string TimeText { get; }
    public bool IsError { get; }
    public string Headline { get; }
    public string Message { get; }
    public string Context { get; }
}

/// <summary>ViewModel единого окна «Журнал ошибок».</summary>
public partial class ErrorLogViewModel : ViewModelBase
{
    private readonly Window _window;

    public ErrorLogViewModel(Window window)
    {
        _window = window;
        ErrorLog.Changed += Refresh;
        Refresh();
        _window.Closed += (_, _) => ErrorLog.Changed -= Refresh;
    }

    public IReadOnlyList<ErrorRow> Entries { get; private set; } = Array.Empty<ErrorRow>();

    public bool IsEmpty => Entries.Count == 0;

    public string Summary =>
        Entries.Count == 0
            ? "Ошибок не зафиксировано."
            : $"Всего записей в этой сессии: {Entries.Count}. Полный технический текст — по кнопке «Копировать всё» и в файле errors.log.";

    private void Refresh()
    {
        Entries = ErrorLog.Snapshot().Select(e => new ErrorRow(e)).ToList();
        OnPropertyChanged(nameof(Entries));
        OnPropertyChanged(nameof(IsEmpty));
        OnPropertyChanged(nameof(Summary));
        if (ErrorLog.NewCount > 0)
            ErrorLog.MarkSeen();
    }

    [RelayCommand]
    private Task CopyAllAsync()
    {
        var text = ErrorLog.AsText();
        if (string.IsNullOrWhiteSpace(text)) return Task.CompletedTask;
        try
        {
            var clipboard = TopLevel.GetTopLevel(_window)?.Clipboard;
            clipboard?.SetTextAsync(text);
        }
        catch
        {
            // буфер обмена может быть недоступен (headless) — не страшно
        }
        return Task.CompletedTask;
    }

    [RelayCommand]
    private void Clear() => ErrorLog.Clear();

    [RelayCommand]
    private void Close() => _window.Close();
}
