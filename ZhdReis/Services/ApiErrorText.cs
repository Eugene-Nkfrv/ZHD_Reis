using System;
using System.Text.RegularExpressions;

namespace ZhdReis.Services;

/// <summary>
/// Переводит «сырые» сообщения PostgreSQL (которые сервер возвращает с кодом
/// 409/400) в понятные пользователю формулировки. Технический текст при этом
/// сохраняется в журнале ошибок целиком.
/// </summary>
public static partial class ApiErrorText
{
    [GeneratedRegex(@"violates unique constraint ""(?<name>[^""]+)""")]
    private static partial Regex UniqueRegex();

    [GeneratedRegex(@"violates foreign key constraint ""(?<name>[^""]+)""")]
    private static partial Regex FkRegex();

    [GeneratedRegex(@"null value in column ""(?<col>[^""]+)""")]
    private static partial Regex NotNullRegex();

    [GeneratedRegex(@"violates check constraint ""(?<name>[^""]+)""")]
    private static partial Regex CheckRegex();

    /// <summary>«ERROR: insert or update … violates …» → короткий русский текст.</summary>
    public static string Humanize(string message)
    {
        if (string.IsNullOrWhiteSpace(message))
            return "Сервер вернул ошибку без описания";

        var m = UniqueRegex().Match(message);
        if (m.Success)
            return "Такая запись уже существует (нарушение уникальности). Измените название/номер и повторите.";

        m = FkRegex().Match(message);
        if (m.Success)
            return "Связанная запись не найдена — либо запись используется в других таблицах и её нельзя удалить/изменить.";

        m = NotNullRegex().Match(message);
        if (m.Success)
            return $"Не заполнено обязательное поле «{FieldTitle(m.Groups["col"].Value)}».";

        m = CheckRegex().Match(message);
        if (m.Success)
            return "Значение не прошло проверку в БД (CHECK). Проверьте границы и корректность полей.";

        // Сообщения триггеров в БД уже на русском — показываем как есть.
        return message;
    }

    private static string FieldTitle(string column) => column switch
    {
        "serial_number" => "Заводской номер",
        "number" => "Номер вагона",
        "name" => "Название",
        "login" => "Логин",
        "password" => "Пароль",
        _ => column,
    };
}
