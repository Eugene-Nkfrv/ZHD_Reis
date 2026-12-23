using Avalonia.Controls;
using ZhdReis.ViewModels;

namespace ZhdReis.Views;

/// <summary>Страница «Карта сети». Данные подгружаются при первом показе.</summary>
public partial class MapView : UserControl
{
    public MapView()
    {
        InitializeComponent();
        Loaded += async (_, _) =>
        {
            if (DataContext is MapViewModel vm)
                await vm.InitializeAsync();
        };
    }
}
