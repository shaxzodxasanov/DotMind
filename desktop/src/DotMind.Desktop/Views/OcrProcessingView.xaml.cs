using System.Windows.Controls;
using DotMind.Desktop.ViewModels;

namespace DotMind.Desktop.Views;

public partial class OcrProcessingView : Page
{
    public OcrProcessingView(OcrProcessingViewModel vm)
    {
        DataContext = vm;
        InitializeComponent();
    }
}
