using System;

namespace ZhdReis.Services;

/// <summary>Географические расчёты для карты участка.</summary>
public static class GeoMath
{
    private const double EarthRadiusKm = 6371.0088;

    /// <summary>Расстояние между двумя точками по формуле гаверсинусов, км.</summary>
    public static double HaversineKm(double lat1, double lon1, double lat2, double lon2)
    {
        var dLat = ToRad(lat2 - lat1);
        var dLon = ToRad(lon2 - lon1);
        var a = Math.Sin(dLat / 2) * Math.Sin(dLat / 2)
                + Math.Cos(ToRad(lat1)) * Math.Cos(ToRad(lat2)) * Math.Sin(dLon / 2) * Math.Sin(dLon / 2);
        return EarthRadiusKm * 2 * Math.Atan2(Math.Sqrt(a), Math.Sqrt(1 - a));
    }

    private static double ToRad(double deg) => deg * Math.PI / 180.0;

    /// <summary>Русская плюрализация: 1 год / 2 года / 5 лет.</summary>
    public static string PluralRu(int n, string one, string few, string many)
    {
        var abs = Math.Abs(n) % 100;
        if (abs is >= 11 and <= 14) return many;
        var last = abs % 10;
        return last switch
        {
            1 => one,
            >= 2 and <= 4 => few,
            _ => many,
        };
    }

    /// <summary>Формат минут пути: 100 -> «1 ч 40 м», 125 -> «2 ч 05 м», 55 -> «55 м».</summary>
    public static string FormatTravelTime(int minutes)
    {
        if (minutes < 60) return $"{minutes} м";
        var h = minutes / 60;
        var m = minutes % 60;
        return m == 0 ? $"{h} ч" : $"{h} ч {m:D2} м";
    }

    /// <summary>Число с пробелом-разделителем разрядов: 5200 -> «5 200».</summary>
    public static string Num(object value) => string.Format(new System.Globalization.CultureInfo("ru-RU"), "{0:N0}", value);
}
