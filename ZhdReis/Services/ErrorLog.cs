using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;

namespace ZhdReis.Services;

/// <summary>Важность записи журнала ошибок.</summary>
public enum ErrorSeverity
{
    /// <summary>Ошибка пользовательского действия (сохранение, удаление…):
    /// журнал открывается автоматически.</summary>
    Error,
    /// <summary>Фоновый сбой (опрос симуляции, загрузка справочников):
    /// пишется в журнал молча, без открытия окна.</summary>
    Info,
}

/// <summary>Одна запись журнала ошибок.</summary>
public sealed class ErrorEntry
{
    public DateTime Time { get; init; }
    public string Context { get; init; } = "";
    public ErrorSeverity Severity { get; init; }
    public string Kind { get; init; } = "";
    public string Message { get; init; } = "";
    public string? Details { get; init; }

    /// <summary>Короткое «12:34:56 · Контекст · Тип — сообщение».</summary>
    public string OneLine() =>
        $"{Time:HH:mm:ss} · {Context} · {Kind}: {Message.Replace('\n', ' ')}";

    /// <summary>Полное представление для копирования/файла.</summary>
    public string Full() =>
        $"{Time:yyyy-MM-dd HH:mm:ss} | {Context} | {Kind} | {Message}"
        + (string.IsNullOrEmpty(Details) ? "" : $"\n{Details}");
}

/// <summary>
/// Единый журнал всех ошибок приложения. Любое исключение — из HTTP-запросов,
/// БД, интерфейса или фоновых потоков — попадает сюда, дублируется в файл
/// errors.log рядом с программой и показывается в окне «Журнал ошибок».
/// Никакое исключение больше не роняет приложение молча.
/// </summary>
public static class ErrorLog
{
    private const int MaxEntries = 400;
    private static readonly object Gate = new();
    private static readonly List<ErrorEntry> EntriesList = new();
    private static string? _lastKey;
    private static DateTime _lastTime;

    private static readonly string LogPath =
        Path.Combine(AppContext.BaseDirectory, "errors.log");

    /// <summary>Появились новые, ещё не просмотренные ошибки (для значка в шапке).</summary>
    public static int NewCount { get; private set; }

    /// <summary>Последний добавленный контекст — чтобы показать его в шапке сразу.</summary>
    public static string? LastContext { get; private set; }

    /// <summary>Важность последней записи (для политики авто-открытия окна).</summary>
    public static ErrorSeverity? LastSeverity { get; private set; }

    public static event Action? Changed;

    static ErrorLog()
    {
        try
        {
            // Подгружаем хвост прошлой сессии, чтобы журнал был «единым местом»,
            // где видны все ошибки, включая те, что случились до запуска.
            if (!File.Exists(LogPath)) return;
            var lines = File.ReadAllLines(LogPath);
            foreach (var line in lines.TakeLast(120))
            {
                var entry = ParseLine(line);
                if (entry is not null)
                    lock (Gate) { EntriesList.Add(entry); }
            }
        }
        catch
        {
            // журнал не должен сам ронять приложение
        }
    }

    /// <summary>Записать ошибку в журнал и в файл errors.log.</summary>
    public static void Report(Exception ex, string context, ErrorSeverity severity = ErrorSeverity.Error)
        => Report(ex.Message, ex.GetType().Name, ex.ToString(), context, severity);

    /// <summary>Записать ошибку по тексту (без исключения).</summary>
    public static void Report(string message, string kind, string? details, string context,
        ErrorSeverity severity = ErrorSeverity.Error)
    {
        try
        {
            var now = DateTime.Now;
            var key = kind + "|" + message;
            lock (Gate)
            {
                // подряд идущие одинаковые ошибки (например, сервер недоступен
                // и таймер стреляет каждые 5 секунд) не засоряют журнал
                if (_lastKey == key && (now - _lastTime).TotalSeconds < 60)
                {
                    _lastTime = now;
                    return;
                }
                _lastKey = key;
                _lastTime = now;

                var entry = new ErrorEntry
                {
                    Time = now,
                    Context = string.IsNullOrWhiteSpace(context) ? "Приложение" : context,
                    Severity = severity,
                    Kind = kind,
                    Message = Clean(message),
                    Details = string.IsNullOrWhiteSpace(details) ? null : details,
                };
                EntriesList.Add(entry);
                if (EntriesList.Count > MaxEntries)
                    EntriesList.RemoveRange(0, EntriesList.Count - MaxEntries);
                if (severity == ErrorSeverity.Error)
                    NewCount++;
                LastSeverity = severity;
                LastContext = entry.Context;
            }
            AppendToFile(message, kind, details, context, now, severity);
        }
        catch
        {
            // сами ошибки журнала не должны ломать приложение
        }

        RaiseChanged();
    }

    private static void RaiseChanged()
    {
        var handler = Changed;
        if (handler is null) return;
        try
        {
            if (Avalonia.Threading.Dispatcher.UIThread.CheckAccess())
                handler();
            else
                Avalonia.Threading.Dispatcher.UIThread.Post(handler);
        }
        catch
        {
            // Dispatcher может отсутствовать (не-UI тесты) — вызываем напрямую
            handler();
        }
    }

    private static string Clean(string message)
        => (message ?? "").Replace('\r', ' ').Replace('\n', ' ').Trim();

    private static void AppendToFile(string message, string kind, string? details, string context, DateTime now, ErrorSeverity severity)
    {
        try
        {
            File.AppendAllText(LogPath,
                $"{now:yyyy-MM-dd HH:mm:ss} | {severity} | {context} | {kind} | {Clean(message)}"
                + (string.IsNullOrWhiteSpace(details) ? "" : $" ||| {details.Replace("\r", "")}")
                + Environment.NewLine,
                Encoding.UTF8);
        }
        catch
        {
            // каталог может быть недоступен для записи — молча игнорируем
        }
    }

    private static ErrorEntry? ParseLine(string line)
    {
        try
        {
            var parts = line.Split('|');
            if (parts.Length < 5) return null;
            if (!DateTime.TryParse(parts[0], out var time)) return null;
            return new ErrorEntry
            {
                Time = time,
                Severity = parts[1].Trim() == "Error" ? ErrorSeverity.Error : ErrorSeverity.Info,
                Context = parts[2].Trim(),
                Kind = parts[3].Trim(),
                Message = parts[4].Trim(),
            };
        }
        catch
        {
            return null;
        }
    }

    /// <summary>Копия записок (новые сверху).</summary>
    public static IReadOnlyList<ErrorEntry> Snapshot()
    {
        lock (Gate)
        {
            var copy = EntriesList.ToList();
            copy.Reverse();
            return copy;
        }
    }

    /// <summary>Полный текст журнала — для копирования.</summary>
    public static string AsText()
    {
        lock (Gate)
            return string.Join(Environment.NewLine + Environment.NewLine,
                Enumerable.Reverse(EntriesList).Select(e => e.Full()));
    }

    /// <summary>Пользователь открыл журнал — сбрасываем счётчик «новых».</summary>
    public static void MarkSeen()
    {
        lock (Gate)
        {
            if (NewCount == 0) return; // без событий — не зацикливаем подписчиков
            NewCount = 0;
        }
        LastSeverity = null;
        RaiseChanged();
    }

    /// <summary>Очистить журнал (файл сохраняется).</summary>
    public static void Clear()
    {
        lock (Gate)
        {
            EntriesList.Clear();
            _lastKey = null;
        }
        NewCount = 0;
        RaiseChanged();
    }
}
