using System.Windows.Controls;
using DotMind.Desktop.ViewModels;

namespace DotMind.Desktop.Views;

public partial class ExportView : Page
{
    public ExportView(ExportViewModel vm)
    {
        DataContext = vm;
        InitializeComponent();
    }
}
