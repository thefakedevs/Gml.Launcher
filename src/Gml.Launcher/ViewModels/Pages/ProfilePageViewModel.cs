using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reactive.Concurrency;
using System.Threading.Tasks;
using Avalonia.Platform.Storage;
using Gml.Client;
using Gml.Client.Interfaces;
using Gml.Client.Models;
using Gml.Launcher.Assets;
using Gml.Launcher.Core.Services;
using Gml.Launcher.ViewModels.Base;
using GmlCore.Interfaces;
using ReactiveUI;
using ReactiveUI.Fody.Helpers;
using Sentry;

namespace Gml.Launcher.ViewModels.Pages;

public class ProfilePageViewModel : PageViewModelBase
{
    private readonly IGmlClientManager _manager;
    private readonly ISkinUploadService _skinUploadService;
    
    [Reactive] public string TextureUrl { get; set; }
    [Reactive] public ILauncherUser LauncherUser { get; set; }
    [Reactive] public bool IsUploading { get; set; }
    [Reactive] public string UploadStatusMessage { get; set; }
    [Reactive] public bool IsSlimModel { get; set; }
    
    internal ProfilePageViewModel(
        IScreen screen,
        ILauncherUser launcherUser,
        IGmlClientManager manager,
        ISkinUploadService skinUploadService,
        ILocalizationService? localizationService = null) : base(screen,
        localizationService)
    {
        LauncherUser = launcherUser ?? throw new ArgumentNullException(nameof(launcherUser));
        _manager = manager;
        _skinUploadService = skinUploadService;

        RxApp.TaskpoolScheduler.Schedule(LoadData);
    }

    public new string Title => LocalizationService.GetString(ResourceKeysDictionary.MainPageTitle);

    private async void LoadData()
    {
        try
        {
            Debug.WriteLine($"[{DateTime.Now:HH:mm:ss:fff}] Loading texture data...]");
            
            var login = LauncherUser.Name ?? string.Empty;
            var authToken = LauncherUser.AccessToken ?? string.Empty;
            
            // Пробуем получить скин через новый API с токеном
            var skinUrl = await _skinUploadService.GetSkinUrlAsync(login, authToken);
            
            if (!string.IsNullOrEmpty(skinUrl))
            {
                TextureUrl = skinUrl;
                Debug.WriteLine($"[{DateTime.Now:HH:mm:ss:fff}] Textures loaded from API: {TextureUrl}");
            }
            else
            {
                // Fallback: используем старый метод
                var userTextureInfo = await _manager.GetTexturesByName(LauncherUser.Name);
                if (userTextureInfo is not null)
                {
                    TextureUrl = userTextureInfo.FullSkinUrl ?? string.Empty;
                    Debug.WriteLine($"[{DateTime.Now:HH:mm:ss:fff}] Textures loaded from manager: {TextureUrl}");
                }
            }
        }
        catch (Exception exception)
        {
            Debug.WriteLine($"[{DateTime.Now:HH:mm:ss:fff}] Error loading texture: {exception.Message}");
            SentrySdk.CaptureException(exception);
        }
    }

    /// <summary>
    /// Обновляет превью скина с обходом кеша
    /// </summary>
    private async Task RefreshSkinPreview()
    {
        try
        {
            Debug.WriteLine($"[{DateTime.Now:HH:mm:ss:fff}] Refreshing skin preview...");
            
            var login = LauncherUser.Name ?? string.Empty;
            var authToken = LauncherUser.AccessToken ?? string.Empty;
            
            // Получаем URL скина с токеном авторизации
            var skinUrl = await _skinUploadService.GetSkinUrlAsync(login, authToken);
            
            if (!string.IsNullOrEmpty(skinUrl))
            {
                TextureUrl = skinUrl;
                Debug.WriteLine($"[{DateTime.Now:HH:mm:ss:fff}] Skin preview refreshed: {TextureUrl}");
            }
            else
            {
                Debug.WriteLine($"[{DateTime.Now:HH:mm:ss:fff}] Failed to get skin URL, trying fallback...");
                
                // Fallback: пробуем старый метод
                var userTextureInfo = await _manager.GetTexturesByName(LauncherUser.Name);
                if (userTextureInfo is not null)
                {
                    var baseUrl = userTextureInfo.FullSkinUrl ?? string.Empty;
                    if (!string.IsNullOrEmpty(baseUrl))
                    {
                        var separator = baseUrl.Contains('?') ? "&" : "?";
                        TextureUrl = $"{baseUrl}{separator}t={DateTime.UtcNow.Ticks}";
                    }
                }
            }
        }
        catch (Exception exception)
        {
            Debug.WriteLine($"[{DateTime.Now:HH:mm:ss:fff}] Error refreshing skin: {exception.Message}");
            SentrySdk.CaptureException(exception);
        }
    }

    public async Task UploadSkinAsync()
    {
        try
        {
            IsUploading = true;
            UploadStatusMessage = "Выбор файла...";

            // Получаем главное окно для диалога
            var topLevel = Avalonia.Application.Current?.ApplicationLifetime is 
                Avalonia.Controls.ApplicationLifetimes.IClassicDesktopStyleApplicationLifetime desktop
                ? desktop.MainWindow
                : null;

            if (topLevel == null)
            {
                UploadStatusMessage = "Ошибка: не удалось открыть диалог";
                return;
            }

            // Открываем диалог выбора файла
            var files = await topLevel.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title = "Выберите файл скина",
                AllowMultiple = false,
                FileTypeFilter = new[]
                {
                    new FilePickerFileType("PNG изображения")
                    {
                        Patterns = new[] { "*.png" }
                    }
                }
            });

            if (files.Count == 0)
            {
                UploadStatusMessage = string.Empty;
                IsUploading = false;
                return;
            }

            var file = files[0];
            var filePath = file.Path.LocalPath;

            UploadStatusMessage = "Загрузка скина...";

            // Получаем данные пользователя
            var uuid = LauncherUser.Uuid ?? string.Empty;
            var authToken = LauncherUser.AccessToken ?? string.Empty;
            var login = LauncherUser.Name ?? string.Empty;
            
            // Определяем модель скина на основе чекбокса
            var model = IsSlimModel ? "slim" : "default";

            // Загружаем скин с использованием перегрузки метода
            await using var fileStream = File.OpenRead(filePath);
            var fileName = Path.GetFileName(filePath);
            var success = await _skinUploadService.UploadSkinAsync(fileStream, fileName, uuid, authToken, model, login);

            if (success)
            {
                UploadStatusMessage = "✅ Скин успешно загружен!";
                
                await Task.Delay(2000);
                await RefreshSkinPreview();
            }
            else
            {
                UploadStatusMessage = "❌ Ошибка при загрузке скина";
            }

            // Очищаем сообщение через 3 секунды
            await Task.Delay(3000);
            UploadStatusMessage = string.Empty;
        }
        catch (Exception ex)
        {
            UploadStatusMessage = $"❌ Ошибка: {ex.Message}";
            SentrySdk.CaptureException(ex);
            
            await Task.Delay(3000);
            UploadStatusMessage = string.Empty;
        }
        finally
        {
            IsUploading = false;
        }
    }

}
