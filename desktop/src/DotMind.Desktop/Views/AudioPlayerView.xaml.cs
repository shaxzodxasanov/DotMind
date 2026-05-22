using System.Windows.Controls;
using DotMind.Desktop.ViewModels;

namespace DotMind.Desktop.Views;

public partial class AudioPlayerView : Page
{
    public AudioPlayerView(AudioPlayerViewModel vm)
    {
        DataContext = vm;
        InitializeComponent();
    }
}
