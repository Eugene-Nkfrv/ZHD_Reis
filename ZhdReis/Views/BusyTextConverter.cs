using System;
using System.Globalization;
using Avalonia.Data.Converters;

namespace ZhdReis;

/// <summary>Конвертер для кнопки входа: «Войти» или «Проверяем…».</summary>
public class BusyTextConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
        => value is true ? "Проверяем…" : "Войти";

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => throw new NotSupportedException();
}
