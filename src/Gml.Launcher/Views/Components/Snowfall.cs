using System;
using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Threading;

namespace Gml.Launcher.Views.Components;

public sealed class Snowfall : Control
{
    private readonly record struct Flake(double X, double Y, double Depth, double Phase);

    private readonly Flake[] _flakes = new Flake[240];
    private readonly Stopwatch _clock = new();
    private readonly DispatcherTimer _frame = new() { Interval = TimeSpan.FromMilliseconds(33) };

    public Snowfall()
    {
        var random = Random.Shared;
        for (var i = 0; i < _flakes.Length; i++)
            _flakes[i] = new(random.NextDouble(), random.NextDouble(),
                random.NextDouble(), random.NextDouble() * Math.Tau);

        _frame.Tick += (_, _) => InvalidateVisual();
        DetachedFromVisualTree += (_, _) => SetRunning(false);
    }

    public void SetRunning(bool running)
    {
        IsVisible = running;
        if (running == _frame.IsEnabled) return;
        if (running)
        {
            _clock.Start();
            _frame.Start();
        }
        else
        {
            _frame.Stop();
            _clock.Stop();
        }
    }

    public override void Render(DrawingContext context)
    {
        var seconds = _clock.Elapsed.TotalSeconds;
        var width = Bounds.Width + 40;
        var height = Bounds.Height + 8;
        var count = Math.Min(_flakes.Length, (int)(width * height / 7200));
        foreach (var flake in _flakes.AsSpan(0, count))
        {
            var radius = 0.8 + flake.Depth * 1.6;
            var x = flake.X * width - 20 + 16 * Math.Sin(seconds * 0.75 + flake.Phase);
            var y = (flake.Y * height + seconds * (20 + 36 * flake.Depth)) % height - 4;
            using var opacity = context.PushOpacity(0.27 + 0.48 * flake.Depth);
            context.DrawEllipse(Brushes.White, null, new Point(x, y), radius, radius);
        }
    }
}
