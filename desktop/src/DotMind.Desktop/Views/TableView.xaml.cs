using System.Windows.Controls;
using DotMind.Desktop.ViewModels;

namespace DotMind.Desktop.Views;

public partial class TableView : Page
{
    public TableView(TableViewModel vm)
    {
        DataContext = vm;
        InitializeComponent();
    }
}
