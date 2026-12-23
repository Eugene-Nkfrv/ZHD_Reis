using System;
using Avalonia.Controls;
using ZhdReis.ViewModels;

namespace ZhdReis.Views;

/// <summary>
/// Отдельное окно ОС для создания / редактирования / просмотра записи.
/// Дизайн повторяет основной интерфейс; в режиме просмотра поля заблокированы.
/// </summary>
public partial class RecordWindow : Window
{
    private RecordEditorViewModel? _vm;

    public RecordWindow()
    {
        InitializeComponent();
        DataContextChanged += OnDataContextChanged;
    }

    private void OnDataContextChanged(object? sender, EventArgs e)
    {
        if (_vm is not null)
            _vm.CloseRequested -= OnCloseRequested;
        _vm = DataContext as RecordEditorViewModel;
        if (_vm is not null)
            _vm.CloseRequested += OnCloseRequested;
    }

    private void OnCloseRequested(bool result) => Close(result);
}
