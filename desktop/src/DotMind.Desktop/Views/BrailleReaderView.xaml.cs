using System.Windows.Controls;
using DotMind.Desktop.ViewModels;

namespace DotMind.Desktop.Views;

public partial class BrailleReaderView : Page
{
    public BrailleReaderView(BrailleReaderViewModel vm)
    {
        DataContext = vm;
        InitializeComponent();
    }
}
