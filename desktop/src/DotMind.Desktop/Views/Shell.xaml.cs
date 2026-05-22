// Shell window. Wires NavigationView to a DI-backed page provider and lands on
// the Dashboard on first load.
using DotMind.Desktop.ViewModels;
using Wpf.Ui.Controls;

namespace DotMind.Desktop.Views;

public partial class Shell : FluentWindow
{
    public Shell(ShellViewModel viewModel)
    {
        DataContext = viewModel;
        InitializeComponent();

        RootNavigation.SetPageProviderService(new PageService(App.AppHost.Services));

        Loaded += async (_, _) =>
        {
            RootNavigation.Navigate(typeof(DashboardView));
            await viewModel.InitializeAsync();
        };
    }
}

internal sealed class PageService(IServiceProvider sp) : INavigationViewPageProvider
{
    public object? GetPage(Type pageType) => sp.GetService(pageType);
}
