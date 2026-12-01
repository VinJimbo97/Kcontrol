using System.Windows;

namespace KControl.UI;

/// <summary>
/// Ventana principal. En MVVM la ventana casi no tiene código: todo lo hace el ViewModel
/// (DataContext) y la ventana solo lo "dibuja" mediante bindings en el XAML.
/// </summary>
public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
    }
}
