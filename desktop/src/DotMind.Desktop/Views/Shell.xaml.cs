using System.Windows;
using DotMind.Desktop.ViewModels;
using Wpf.Ui;
using Wpf.Ui.Controls;

namespace DotMind.Desktop.Views;

public partial class Shell : FluentWindow
{
    public Shell(ShellViewModel viewModel)
    {
        DataContext = viewModel;
        InitializeComponent();

        RootNavigation.SetPageService(new PageService(App.AppHost.Services));

        Loaded += async (_, _) =>
        {
            RootNavigation.Navigate(typeof(DashboardView));
            await viewModel.InitializeAsync();
        };
    }
}

internal sealed class PageService(IServiceProvider sp) : IPageService
{
    public T? GetPage<T>() where T : class => sp.GetService(typeof(T)) as T;
    public FrameworkElement? GetPage(Type pageType) => sp.GetService(pageType) as FrameworkElement;
}
