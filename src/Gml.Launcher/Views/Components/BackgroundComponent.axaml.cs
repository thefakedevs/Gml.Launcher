using System.IO;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Media;
using Avalonia.Threading;
using L1.Avalonia.Gif;

namespace Gml.Launcher.Views.Components;

public class BackgroundComponent : TemplatedControl
{
    private Image? _oldImage;
    private Image? _newImage;
    private GifImage? _oldGif;
    private GifImage? _newGif;

    public static readonly StyledProperty<IImage?> SourceProperty =
        AvaloniaProperty.Register<BackgroundComponent, IImage?>(
            nameof(Source));

    public static readonly StyledProperty<Stream?> SourceStreamProperty =
        AvaloniaProperty.Register<BackgroundComponent, Stream?>(
            nameof(SourceStream));

    public static readonly StyledProperty<double> BlurRadiusProperty =
        AvaloniaProperty.Register<BackgroundComponent, double>(
            nameof(BlurRadius), defaultValue: 0.0);

    static BackgroundComponent()
    {
        SourceProperty.Changed.AddClassHandler<BackgroundComponent>((sender, e) => sender.OnSourceChanged(e));
        SourceStreamProperty.Changed.AddClassHandler<BackgroundComponent>((sender, e) => sender.OnSourceStreamChanged(e));
    }

    public IImage? Source
    {
        get => GetValue(SourceProperty);
        set => SetValue(SourceProperty, value);
    }

    public Stream? SourceStream
    {
        get => GetValue(SourceStreamProperty);
        set => SetValue(SourceStreamProperty, value);
    }

    public double BlurRadius
    {
        get => GetValue(BlurRadiusProperty);
        set => SetValue(BlurRadiusProperty, value);
    }

    protected override void OnApplyTemplate(TemplateAppliedEventArgs e)
    {
        base.OnApplyTemplate(e);

        _oldImage = e.NameScope.Find<Image>("PART_OldImage");
        _newImage = e.NameScope.Find<Image>("PART_Image");
        _oldGif = e.NameScope.Find<GifImage>("PART_OldGif");
        _newGif = e.NameScope.Find<GifImage>("PART_GifImage");
        
        // Принудительно обновляем, если источник уже установлен
        if (Source != null && _newImage != null)
        {
            _newImage.Opacity = 1;
            _newImage.IsVisible = true;
        }
        if (SourceStream != null && _newGif != null)
        {
            _newGif.Opacity = 1;
            _newGif.IsVisible = true;
        }
    }

    private async void OnSourceChanged(AvaloniaPropertyChangedEventArgs e)
    {
        if (_newImage == null || _oldImage == null) return;

        var newSource = e.NewValue as IImage;

        if (newSource == null)
        {
            // Fade out
            _newImage.Opacity = 0;
            _oldImage.Opacity = 0;
            return;
        }

        // Копируем текущее изображение в старое
        if (_newImage.Source != null && _newImage.Opacity > 0)
        {
            _oldImage.Source = _newImage.Source;
            _oldImage.IsVisible = true;
            _oldImage.Opacity = 1;
        }

        // Скрываем GIF если был
        if (_newGif != null) _newGif.Opacity = 0;
        if (_oldGif != null) _oldGif.Opacity = 0;

        // Устанавливаем новое изображение
        _newImage.Source = newSource;
        _newImage.IsVisible = true;

        // Crossfade
        await Dispatcher.UIThread.InvokeAsync(async () =>
        {
            _newImage.Opacity = 1;
            _oldImage.Opacity = 0;

            await System.Threading.Tasks.Task.Delay(600);
            _oldImage.IsVisible = false;
        });
    }

    private async void OnSourceStreamChanged(AvaloniaPropertyChangedEventArgs e)
    {
        if (_newGif == null || _oldGif == null) return;

        var newStream = e.NewValue as Stream;

        if (newStream == null)
        {
            // Fade out
            _newGif.Opacity = 0;
            _oldGif.Opacity = 0;
            return;
        }

        // Копируем текущий GIF в старый
        if (_newGif.SourceStream != null && _newGif.Opacity > 0)
        {
            _oldGif.SourceStream = _newGif.SourceStream;
            _oldGif.IsVisible = true;
            _oldGif.Opacity = 1;
        }

        // Скрываем статичное изображение если было
        if (_newImage != null) _newImage.Opacity = 0;
        if (_oldImage != null) _oldImage.Opacity = 0;

        // Устанавливаем новый GIF
        _newGif.SourceStream = newStream;
        _newGif.IsVisible = true;

        // Crossfade
        await Dispatcher.UIThread.InvokeAsync(async () =>
        {
            _newGif.Opacity = 1;
            _oldGif.Opacity = 0;

            await System.Threading.Tasks.Task.Delay(600);
            _oldGif.IsVisible = false;
        });
    }
}
