namespace ZhdReis.Models;

/// <summary>Вариант бейджа-пилюли (цветовая схема из макета).</summary>
public enum BadgeKind
{
    Green,
    Amber,
    Red,
    Gray,
    Blue,
}

/// <summary>Ячейка-бейдж для таблиц: «Доступна», «⚠ Инцидент», «78 %» и т.п.</summary>
public sealed class BadgeCell
{
    public BadgeCell(string text, BadgeKind kind, bool withDot = true)
    {
        Text = text;
        Kind = kind;
        WithDot = withDot;
    }

    public string Text { get; }
    public BadgeKind Kind { get; }
    public bool WithDot { get; }
}

/// <summary>Текстовая ячейка таблицы с вариантами начертания.</summary>
public sealed class TextCell
{
    public TextCell(string text, bool bold = false, bool mono = false)
    {
        Text = text;
        Bold = bold;
        Mono = mono;
    }

    public string Text { get; }
    public bool Bold { get; }
    public bool Mono { get; }
}
