using System;
using System.IO;
using System.Net.Http;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Media.Imaging;
using Gml.Launcher.Views.Components;
using L1.Avalonia.Gif.Decoding;
using Sentry;

namespace Gml.Launcher.Core.Converters;

public class AsyncStreamToImageLoader
{
    public static readonly AttachedProperty<string> SourceProperty =
        AvaloniaProperty.RegisterAttached<AsyncStreamToImageLoader, BackgroundComponent, string>("Source");

    static AsyncStreamToImageLoader()
    {
        SourceProperty.Changed.AddClassHandler<BackgroundComponent>(OnSourceChanged);

        TempPath = Path.GetTempPath();
    }

    private static string TempPath { get; }

    private static async void OnSourceChanged(BackgroundComponent sender, AvaloniaPropertyChangedEventArgs args)
    {
        try
        {
            var url = args.GetNewValue<string>();

            System.Diagnostics.Debug.WriteLine($"[AsyncStreamToImageLoader] URL received: {url ?? "NULL"}");

            if (string.IsNullOrEmpty(url))
            {
                System.Diagnostics.Debug.WriteLine("[AsyncStreamToImageLoader] URL is null or empty, setting Source to null");
                sender.Source = null;
                sender.SourceStream = null;
                return;
            }

            if (string.IsNullOrEmpty(url) || !ValidateUrl(url))
            {
                System.Diagnostics.Debug.WriteLine($"[AsyncStreamToImageLoader] URL validation failed: {url}");
                sender.Source = null;
                sender.SourceStream = null;
                return;
            }

            // Заменяем http на https для безопасного соединения
            if (url.StartsWith("http://", StringComparison.OrdinalIgnoreCase))
            {
                url = "https://" + url.Substring(7);
                System.Diagnostics.Debug.WriteLine($"[AsyncStreamToImageLoader] Replaced http with https: {url}");
            }

            System.Diagnostics.Debug.WriteLine($"[AsyncStreamToImageLoader] Starting download from: {url}");

            // Извлекаем имя файла из URL без query-параметров для кэширования
            var uri = new Uri(url);
            var fileNameFromUrl = Path.GetFileName(uri.AbsolutePath);
            var fileName = new FileInfo(Path.Combine(TempPath, fileNameFromUrl));

            System.Diagnostics.Debug.WriteLine($"[AsyncStreamToImageLoader] Cache file path: {fileName.FullName}");

            // Проверяем возраст кэша - если файл старше 5 минут, перезагружаем
            var shouldRedownload = !fileName.Exists || 
                                   fileName.Length == 0 || 
                                   (DateTime.Now - fileName.LastWriteTime).TotalMinutes > 5;

            if (shouldRedownload)
            {
                System.Diagnostics.Debug.WriteLine($"[AsyncStreamToImageLoader] Downloading file from server...");
                using var client = new HttpClient();
                
                // Добавляем заголовки для обхода кэша браузера/прокси
                client.DefaultRequestHeaders.CacheControl = new System.Net.Http.Headers.CacheControlHeaderValue
                {
                    NoCache = true,
                    NoStore = true
                };
                client.DefaultRequestHeaders.Add("Pragma", "no-cache");

                var httpResponse = await client.GetAsync(url);
                System.Diagnostics.Debug.WriteLine($"[AsyncStreamToImageLoader] HTTP Status: {httpResponse.StatusCode}");
                System.Diagnostics.Debug.WriteLine($"[AsyncStreamToImageLoader] Content-Type: {httpResponse.Content.Headers.ContentType}");
                System.Diagnostics.Debug.WriteLine($"[AsyncStreamToImageLoader] Content-Length: {httpResponse.Content.Headers.ContentLength}");

                if (!httpResponse.IsSuccessStatusCode)
                {
                    System.Diagnostics.Debug.WriteLine($"[AsyncStreamToImageLoader] HTTP request failed with status: {httpResponse.StatusCode}");
                    sender.Source = null;
                    return;
                }

                var response = await httpResponse.Content.ReadAsByteArrayAsync();
                System.Diagnostics.Debug.WriteLine($"[AsyncStreamToImageLoader] Downloaded {response.Length} bytes");

                if (response.Length == 0)
                {
                    System.Diagnostics.Debug.WriteLine($"[AsyncStreamToImageLoader] Downloaded file is empty!");
                    sender.Source = null;
                    return;
                }

                using var stream = new MemoryStream(response);
                await ConvertStreamToFile(stream, fileName.FullName);
                System.Diagnostics.Debug.WriteLine($"[AsyncStreamToImageLoader] File saved to cache");
            }
            else
            {
                System.Diagnostics.Debug.WriteLine($"[AsyncStreamToImageLoader] Using cached file");
            }

            var fileStream = File.OpenRead(fileName.FullName);

            if (GifDecoder.IsGifStream(fileStream))
            {
                System.Diagnostics.Debug.WriteLine($"[AsyncStreamToImageLoader] Detected GIF format");
                sender.SourceStream = fileStream;
                sender.Source = null;
            }
            else
            {
                System.Diagnostics.Debug.WriteLine($"[AsyncStreamToImageLoader] Detected static image format");
                sender.Source = new Bitmap(fileStream);
                sender.SourceStream = null;
            }

            System.Diagnostics.Debug.WriteLine($"[AsyncStreamToImageLoader] Image loaded successfully");
        }
        catch (Exception exception)
        {
            System.Diagnostics.Debug.WriteLine($"[AsyncStreamToImageLoader] ERROR: {exception.Message}");
            SentrySdk.CaptureException(exception);
        }
    }

    private static async Task ConvertStreamToFile(Stream input, string filePath)
    {
        var fileInfo = new FileInfo(filePath);

        if (!fileInfo.Directory!.Exists) fileInfo.Directory.Create();

        await using var fileStream = File.Create(filePath);
        await input.CopyToAsync(fileStream);
    }

    private static bool ValidateUrl(string url)
    {
        var isValidUri = Uri.TryCreate(url, UriKind.Absolute, out var uriResult);
        var isValidScheme = uriResult != null && (uriResult.Scheme == Uri.UriSchemeHttp || uriResult.Scheme == Uri.UriSchemeHttps);
        
        // Извлекаем имя файла из пути URL без query-параметров
        var fileName = uriResult != null ? Path.GetFileName(uriResult.AbsolutePath) : string.Empty;
        var isValidGuid = !string.IsNullOrEmpty(fileName) && Guid.TryParse(fileName, out _);

        System.Diagnostics.Debug.WriteLine($"[AsyncStreamToImageLoader] ValidateUrl: {url}");
        System.Diagnostics.Debug.WriteLine($"  - Valid URI: {isValidUri}");
        System.Diagnostics.Debug.WriteLine($"  - Valid Scheme: {isValidScheme}");
        System.Diagnostics.Debug.WriteLine($"  - FileName: {fileName}");
        System.Diagnostics.Debug.WriteLine($"  - Valid GUID: {isValidGuid}");

        return isValidUri && isValidScheme && isValidGuid;
    }

    public static void SetSource(BackgroundComponent obj, string value)
    {
        obj.SetValue(SourceProperty, value);
    }

    public static string GetSource(BackgroundComponent obj)
    {
        return obj.GetValue(SourceProperty);
    }
}
