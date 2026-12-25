using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using Avalonia.ReactiveUI;
using Gml.Launcher.ViewModels;
using ReactiveUI;

namespace Gml.Launcher.Views;

public partial class MainWindow : ReactiveWindow<MainWindowViewModel>
{
    private readonly DispatcherTimer _calendar = new() { Interval = TimeSpan.FromMinutes(1) };

    public MainWindow()
    {
        this.WhenActivated(_ => { });
        InitializeComponent();
        _calendar.Tick += (_, _) => UpdateSeason();
        this.GetObservable(IsVisibleProperty).Subscribe(visible =>
        {
            if (visible) _calendar.Start();
            else _calendar.Stop();
            UpdateSeason();
        });
        this.GetObservable(WindowStateProperty).Subscribe(_ => UpdateSeason());

#if DEBUG
        this.AttachDevTools();
#endif
    }

    internal static bool IsWinter(DateTime date) =>
        date is { Month: 12, Day: >= 20 } or { Month: 1, Day: <= 20 };

    private void UpdateSeason()
    {
        var winter = IsWinter(DateTime.Now);
        if (!Resources.TryGetValue("ShowWinterBackground", out var current) || !Equals(current, winter))
        {
            Resources["ShowWinterBackground"] = winter;
            Resources["ShowRegularBackground"] = !winter;
        }
        Snow.SetRunning(winter && IsVisible && WindowState != WindowState.Minimized);
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);

        if (DataContext is MainWindowViewModel viewModel)
            viewModel.GameLaunched.Subscribe(isActive =>
            {
                if (isActive)
                    Hide();
                else
                    Show();
            });
    }

    protected override void OnClosed(EventArgs e)
    {
        SendCloseEvent();

        base.OnClosed(e);
    }

    private void SendCloseEvent()
    {
        if (DataContext is MainWindowViewModel viewModel)
            viewModel.OnClosed.OnNext(false);
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        if (e.Source is Rectangle rectangle)
        {
            BeginMoveDrag(e);
        }
    }

    private void WindowClosed(object? sender, EventArgs e)
    {
        SendCloseEvent();
    }
}
