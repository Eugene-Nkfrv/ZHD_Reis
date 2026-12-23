using System;
using System.Globalization;
using Avalonia.Data.Converters;

namespace ZhdReis;

/// <summary>Непустая строка / не-null объект → true (для видимости сообщений об ошибках).</summary>
public sealed class ObjectToBoolConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        return value switch
        {
            null => false,
            string s => s.Length > 0,
            bool b => b,
            _ => true,
        };
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => throw new NotSupportedException();
}
