using System.Windows.Input;
using Avalonia.Input;
using Avalonia.Markup.Xaml;
using Avalonia.ReactiveUI;
using Gml.Launcher.ViewModels.Pages;
using ReactiveUI;

namespace Gml.Launcher.Views.Pages;

public partial class LoginPageView : ReactiveUserControl<LoginPageViewModel>
{
    public LoginPageView()
    {
        this.WhenActivated(disposables => { });
        AvaloniaXamlLoader.Load(this);
    }

    private void OnOpenInBrowserClick(object? sender, PointerPressedEventArgs e)
    {
        if (DataContext is LoginPageViewModel viewModel && viewModel.OpenInBrowserCommand is ICommand command)
        {
            if (command.CanExecute(null))
            {
                command.Execute(null);
            }
        }
    }

    private void OnShowQrCodeClick(object? sender, PointerPressedEventArgs e)
    {
        if (DataContext is LoginPageViewModel viewModel && viewModel.ShowQrCodeCommand is ICommand command)
        {
            if (command.CanExecute(null))
            {
                command.Execute(null);
            }
        }
    }
}
