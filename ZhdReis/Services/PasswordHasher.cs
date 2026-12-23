using System;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace ZhdReis.Services;

/// <summary>
/// Хеширование пароля. Сервер при входе сравнивает SHA-256(hex) введённого
/// пароля с колонкой password в БД (см. AuthController). Пароль в открытом
/// виде в БД не хранится нигде и никогда: и демо-данные, и доводящий скрипт,
/// и клиент пишут туда один и тот же формат — hex 64 символа, строчные буквы.
/// </summary>
public static class PasswordHasher
{
    /// <summary>Пароль → «5994471abb…» (hex, строчные). Формат 1:1 с AuthController.</summary>
    public static string Hash(string password)
    {
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(password ?? ""));
        return Convert.ToHexString(bytes).ToLowerInvariant();
    }

    /// <summary>
    /// Для поля «Пароль» в форме пользователя: пустое значение → null (поле
    /// не отправляется на сервер — при редактировании пароль не меняется),
    /// иначе — SHA-256 пароля.
    /// </summary>
    public static string? HashOrNull(string? password)
        => string.IsNullOrEmpty(password) ? null : Hash(password);

    /// <summary>Похоже ли значение на уже захешированный пароль (hex 64 символа).</summary>
    public static bool LooksLikeHash(string? value)
        => value is { Length: 64 }
           && value.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f');
}
