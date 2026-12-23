using System;
using System.Collections.Generic;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using ZhdReis.Models;
using ZhdReis.Services;
using ZhdReis.ViewModels;

namespace ZhdReis.Views;

/// <summary>
/// Универсальная страница раздела с таблицей БД. Шапка и строки таблицы
/// строятся кодом по описанию колонок из Schema — поэтому страница одна,
/// а выглядят все разделы одинаково.
/// </summary>
public partial class EntitySectionView : UserControl
{
    private EntitySectionViewModel? _vm;
    private TableViewModel? _table;
    private readonly Dictionary<Border, object> _rowByBorder = new();

    public EntitySectionView()
    {
        InitializeComponent();
        DataContextChanged += (_, _) => AttachViewModel();
        Loaded += (_, _) => _vm?.OnNavigatedAsync();
    }

    private void AttachViewModel()
    {
        if (DataContext is not EntitySectionViewModel vm) return;
        if (ReferenceEquals(_vm, vm)) return;

        DetachTable();
        if (_vm is not null)
            _vm.PropertyChanged -= OnVmPropertyChanged; // отвязываем СТАРУЮ модель
        _vm = vm;
        _vm.PropertyChanged += OnVmPropertyChanged;
        HookTable(_vm.SelectedTable);
        Rebuild();
    }

    private void OnVmPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(EntitySectionViewModel.SelectedTable))
        {
            DetachTable();
            HookTable(_vm!.SelectedTable);
            Rebuild();
        }
    }

    private void HookTable(TableViewModel? table)
    {
        if (table is null) return;
        _table = table;
        table.Rebuilt += Rebuild;
        table.SelectionChanged += UpdateSelectionClasses;
    }

    private void DetachTable()
    {
        if (_table is null) return;
        _table.Rebuilt -= Rebuild;
        _table.SelectionChanged -= UpdateSelectionClasses;
        _table = null;
    }

    // ---- Построение таблицы ----------------------------------------------

    private void Rebuild()
    {
        var table = _vm?.SelectedTable;
        if (table?.Snapshot is null) return;

        BuildHeader(table);
        RowsHost.Children.Clear();
        _rowByBorder.Clear();

        var index = 0;
        foreach (var entity in table.VisibleRows)
        {
            var row = BuildRow(entity, table, index++);
            RowsHost.Children.Add(row);
        }
        UpdateSelectionClasses();
    }

    private void BuildHeader(TableViewModel table)
    {
        var grid = MakeGrid(table);
        var colIndex = 0;
        foreach (var column in table.Definition.Columns)
        {
            var text = new TextBlock
            {
                Text = column.Header,
                Classes = { "colHeader" },
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(12, 10, 12, 10),
            };
            if (column.Align == ColumnAlign.Center)
            {
                text.TextAlignment = TextAlignment.Center;
                text.HorizontalAlignment = HorizontalAlignment.Stretch;
            }
            Grid.SetColumn(text, colIndex++);
            grid.Children.Add(text);
        }

        HeaderHost.Child = grid;
    }

    private static Grid MakeGrid(TableViewModel table)
    {
        var grid = new Grid();
        foreach (var column in table.Definition.Columns)
            grid.ColumnDefinitions.Add(new ColumnDefinition(column.Weight, GridUnitType.Star));
        return grid;
    }

    private Border BuildRow(object entity, TableViewModel table, int index)
    {
        var border = new Border { Classes = { "table-row" } };
        if (index % 2 == 1)
            border.Classes.Add("alt");

        var grid = MakeGrid(table);
        var colIndex = 0;
        foreach (var column in table.Definition.Columns)
        {
            Control control;
            try
            {
                var cellValue = ((IColumnView)column).Render(entity, table.Snapshot!);
                control = BuildCell(cellValue.Value, column.Align);
            }
            catch (Exception ex)
            {
                // «кривые» данные не должны ронять всю страницу — показываем
                // метку в ячейке и пишем в журнал ошибок
                ErrorLog.Report(ex, $"Отрисовка ячейки «{column.Header}» (раздел «{table.TableTitle}»)",
                    ErrorSeverity.Error);
                control = BuildText("(!)", bold: false, mono: false);
            }
            Grid.SetColumn(control, colIndex++);
            grid.Children.Add(control);
        }

        border.Child = grid;
        border.PointerPressed += (_, _) => table.Select(entity);
        border.DoubleTapped += async (_, _) =>
        {
            try
            {
                await table.RowActivatedCommand.ExecuteAsync(entity);
            }
            catch (Exception ex)
            {
                ErrorLog.Report(ex, $"Открытие записи (раздел «{table.TableTitle}»)", ErrorSeverity.Error);
            }
        };
        _rowByBorder[border] = entity;
        return border;
    }

    private static Control BuildCell(object value, ColumnAlign align)
    {
        var control = value switch
        {
            BadgeCell badge => BuildBadge(badge),
            TextCell text => BuildText(text.Text, text.Bold, text.Mono),
            _ => BuildText(value?.ToString() ?? "", bold: false, mono: false),
        };

        if (align == ColumnAlign.Center && control is Layoutable l)
            l.HorizontalAlignment = HorizontalAlignment.Center;
        return control;
    }

    private static Control BuildBadge(BadgeCell badge)
    {
        var stack = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 6,
            VerticalAlignment = VerticalAlignment.Center,
        };
        if (badge.WithDot)
            stack.Children.Add(new Ellipse());
        stack.Children.Add(new TextBlock { Text = badge.Text });

        var kindClass = badge.Kind switch
        {
            BadgeKind.Green => "green",
            BadgeKind.Amber => "amber",
            BadgeKind.Red => "red",
            BadgeKind.Blue => "blue",
            _ => "gray",
        };
        return new Border { Classes = { "badge", kindClass }, Child = stack };
    }

    private static Control BuildText(string text, bool bold, bool mono)
    {
        var block = new TextBlock
        {
            Text = text,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(12, 0, 12, 0),
            FontWeight = bold ? FontWeight.Bold : FontWeight.Normal,
        };
        if (mono)
            block.Classes.Add("mono");
        return block;
    }

    private void UpdateSelectionClasses()
    {
        var selected = _vm?.SelectedTable?.SelectedEntity;
        foreach (var (border, entity) in _rowByBorder)
            border.Classes.Set("selected", ReferenceEquals(entity, selected));
    }
}
