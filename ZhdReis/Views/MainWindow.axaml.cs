using Avalonia;
using Avalonia.Controls;
using Avalonia.Diagnostics;

namespace ZhdReis.Views;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
#if DEBUG
        this.AttachDevTools();
#endif
    }
}
