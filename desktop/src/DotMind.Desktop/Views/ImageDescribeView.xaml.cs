using System.Windows.Controls;
using DotMind.Desktop.ViewModels;

namespace DotMind.Desktop.Views;

public partial class ImageDescribeView : Page
{
    public ImageDescribeView(ImageDescribeViewModel vm)
    {
        DataContext = vm;
        InitializeComponent();
    }
}
