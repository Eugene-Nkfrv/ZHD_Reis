using Avalonia.Controls;
using Avalonia.Interactivity;

namespace ZhdReis.Views;

/// <summary>Маленькое окно подтверждения удаления.</summary>
public partial class ConfirmWindow : Window
{
    public ConfirmWindow()
    {
        InitializeComponent();
    }

    public ConfirmWindow(string itemDescription) : this()
    {
        MessageText.Text = $"Запись «{itemDescription}» будет удалена. Действие необратимо.";
    }

    private void OnCancel(object? sender, RoutedEventArgs e) => Close(false);

    private void OnDelete(object? sender, RoutedEventArgs e) => Close(true);
}
