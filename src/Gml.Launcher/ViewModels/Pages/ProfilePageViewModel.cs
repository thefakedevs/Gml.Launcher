using System;
using System.Diagnostics;
using System.Reactive;
using System.Reactive.Concurrency;
using System.Reactive.Linq;
using System.Threading.Tasks;
using System.Windows.Input;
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
    private readonly IStorageService _storageService;
    private readonly IDisposable? _refreshTimer;
    [Reactive] public string TextureUrl { get; set; }
    [Reactive] public ILauncherUser LauncherUser { get; set; }
    [Reactive] public bool IsRefreshing { get; set; }

    public ICommand OpenProfileCommand { get; }
    public ReactiveCommand<Unit, Unit> RefreshProfileCommand { get; }

    internal ProfilePageViewModel(
        IScreen screen,
        ILauncherUser launcherUser,
        IGmlClientManager manager,
        IStorageService? storageService = null,
        ILocalizationService? localizationService = null) : base(screen,
        localizationService)
    {
        LauncherUser = launcherUser ?? throw new ArgumentNullException(nameof(launcherUser));
        _manager = manager;
        _storageService = storageService 
            ?? Splat.Locator.Current.GetService<IStorageService>()
            ?? throw new ServiceNotFoundException(typeof(IStorageService));
        
        OpenProfileCommand = ReactiveCommand.Create(OpenProfile);
        RefreshProfileCommand = ReactiveCommand.CreateFromTask(RefreshProfile);

        RxApp.TaskpoolScheduler.Schedule(LoadData);
        
        // Автоматическое обновление каждые 30 секунд
        _refreshTimer = Observable.Timer(TimeSpan.FromSeconds(30), TimeSpan.FromSeconds(30))
            .ObserveOn(RxApp.TaskpoolScheduler)
            .Subscribe(_ => RefreshProfileSilently());
    }

    public new string Title => LocalizationService.GetString(ResourceKeysDictionary.MainPageTitle);

    private async void LoadData()
    {
        try
        {
            Debug.WriteLine($"[{DateTime.Now:HH:mm:ss:fff}] Loading texture data...]");
            var userTextureInfo = await _manager.GetTexturesByName(LauncherUser.Name);

            if (userTextureInfo is null)
                return;

            TextureUrl = userTextureInfo.FullSkinUrl ?? string.Empty;
            Debug.WriteLine($"[{DateTime.Now:HH:mm:ss:fff}] Textures updated: {TextureUrl}");
        }
        catch (Exception exception)
        {
            SentrySdk.CaptureException(exception);
        }
    }

    private async Task RefreshProfile()
    {
        if (IsRefreshing) return;
        
        try
        {
            IsRefreshing = true;
            Debug.WriteLine($"[{DateTime.Now:HH:mm:ss:fff}] Manually refreshing user profile...");
            
            await RefreshUserData();
        }
        finally
        {
            IsRefreshing = false;
        }
    }

    private async void RefreshProfileSilently()
    {
        if (IsRefreshing) return;
        
        try
        {
            Debug.WriteLine($"[{DateTime.Now:HH:mm:ss:fff}] Auto-refreshing user profile...");
            await RefreshUserData();
        }
        catch (Exception exception)
        {
            Debug.WriteLine($"[{DateTime.Now:HH:mm:ss:fff}] Auto-refresh failed: {exception.Message}");
            SentrySdk.CaptureException(exception);
        }
    }

    private async Task RefreshUserData()
    {
        var refreshedUser = await _manager.RefreshUserProfile(LauncherUser.AccessToken);
        
        if (refreshedUser != null)
        {
            // Обновляем локальные данные
            LauncherUser.Name = refreshedUser.Name;
            LauncherUser.Uuid = refreshedUser.Uuid;
            LauncherUser.TextureUrl = refreshedUser.TextureUrl;
            LauncherUser.ExpiredDate = refreshedUser.ExpiredDate;
            
            // Сохраняем в storage
            await _storageService.SetAsync(StorageConstants.User, refreshedUser);
            
            // Обновляем текстуру
            TextureUrl = refreshedUser.TextureUrl;
            
            Debug.WriteLine($"[{DateTime.Now:HH:mm:ss:fff}] Profile refreshed: {refreshedUser.Name}");
        }
        else
        {
            Debug.WriteLine($"[{DateTime.Now:HH:mm:ss:fff}] Failed to refresh profile");
        }
    }

    private void OpenProfile()
    {
        var profileUrl = $"{ResourceKeysDictionary.AuthHost.TrimEnd('/')}/profile";
        Process.Start(new ProcessStartInfo
        {
            FileName = profileUrl,
            UseShellExecute = true
        });
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _refreshTimer?.Dispose();
        }
        base.Dispose(disposing);
    }
}
