using System.Windows.Input;
using Avalonia.Controls;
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

    private async void OnCopyAuthUrlClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (DataContext is not LoginPageViewModel { AuthUrl: { Length: > 0 } authUrl } viewModel)
        {
            return;
        }

        var clipboard = TopLevel.GetTopLevel(this)?.Clipboard;
        if (clipboard is not null)
        {
            await clipboard.SetTextAsync(authUrl);
            viewModel.NotifyAuthUrlCopied();
        }
    }
}
