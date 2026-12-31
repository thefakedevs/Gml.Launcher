using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using GamerVII.Notification.Avalonia;
using Gml.Client;
using Gml.Client.Helpers;
using Gml.Client.Models;
using Gml.Launcher.Assets;
using Gml.Launcher.Core;
using Gml.Launcher.Core.Exceptions;
using Gml.Launcher.Core.Services;
using Gml.Launcher.Models;
using Gml.Launcher.ViewModels.Base;
using Gml.Launcher.ViewModels.Components;
using GmlCore.Interfaces.Enums;
using ReactiveUI;
using ReactiveUI.Fody.Helpers;
using Sentry;
using Splat;
using System;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Reactive.Concurrency;
using System.Reactive.Disposables;
using System.Reactive.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Input;
using Gml.Client.Extensions;
using Gml.Client.Interfaces;
using Gml.Dto.Messages;
using Gml.Dto.News;
using Gml.Dto.Profile;
using GameLoader = GmlCore.Interfaces.Enums.GameLoader;
using IUser = GmlCore.Interfaces.User.IUser;

namespace Gml.Launcher.ViewModels.Pages;

public class OverviewPageViewModel : PageViewModelBase
{
    private readonly IDisposable? _closeEvent;
    private readonly IGmlClientManager _gmlManager;
    private readonly MainWindowViewModel _mainViewModel;
    private readonly IObservable<bool> _onClosed;
    private readonly LogHandler _logHandler;
    private readonly IDisposable _profileNameChanged;
    private readonly IStorageService _storageService;
    private readonly ISystemService _systemService;
    private readonly IBackendChecker _backendChecker;
    private readonly ISettingsService _settingsService;
    private int _profileRequest;

    internal OverviewPageViewModel(IScreen screen,
        ILauncherUser user,
        IObservable<bool> onClosed,
        IGmlClientManager? gmlManager = null,
        ISystemService? systemService = null,
        IStorageService? storageService = null,
        ISettingsService? settingsService = null,
        IBackendChecker? backendChecker = null,
        LogHandler? logHandler = null) : base(screen)
    {
        _mainViewModel = screen as MainWindowViewModel ?? throw new Exception("Not valid screen");
        User = user;
        _onClosed = onClosed;

        _logHandler = logHandler
                      ?? Locator.Current.GetService<LogHandler>()
                      ?? throw new ServiceNotFoundException(typeof(LogHandler));

        _systemService = systemService
                         ?? Locator.Current.GetService<ISystemService>()
                         ?? throw new ServiceNotFoundException(typeof(ISystemService));

        _storageService = storageService
                          ?? Locator.Current.GetService<IStorageService>()
                          ?? throw new ServiceNotFoundException(typeof(IStorageService));

        _gmlManager = gmlManager
                      ?? Locator.Current.GetService<IGmlClientManager>()
                      ?? throw new ServiceNotFoundException(typeof(IGmlClientManager));

        _backendChecker = backendChecker
                          ?? Locator.Current.GetService<IBackendChecker>()
                          ?? throw new ServiceNotFoundException(typeof(IBackendChecker));

        _settingsService = settingsService
                           ?? Locator.Current.GetService<ISettingsService>()
                           ?? throw new ServiceNotFoundException(typeof(ISettingsService));

        GoProfileCommand = ReactiveCommand.CreateFromObservable(
            () => screen.Router.Navigate.Execute(new ProfilePageViewModel(screen, User, _gmlManager, _storageService))
        );

        GoModsCommand = ReactiveCommand.CreateFromObservable(
            () => screen.Router.Navigate.Execute(new ModsPageViewModel(
                screen,
                ListViewModel.SelectedProfile!,
                User,
                _gmlManager,
                _systemService))
        );

        GoSettingsCommand = ReactiveCommand.CreateFromObservable(
            () => screen.Router.Navigate.Execute(new SettingsPageViewModel(
                screen,
                LocalizationService,
                _settingsService,
                _gmlManager))
        );

        HomeCommand = ReactiveCommand.Create(async () => await LoadProfiles());

        _gmlManager.ProfilesChanges
            .ObserveOn(RxApp.MainThreadScheduler)
            .Subscribe(LoadProfilesAsync);

        _closeEvent ??= onClosed.Subscribe(KillGameProcess);
        _profileNameChanged ??= ListViewModel.ProfileChanged.Subscribe(OnProfileChanged);

        LogoutCommand = ReactiveCommand.CreateFromTask(OnLogout);

        PlayCommand = ReactiveCommand.CreateFromTask(StartGame);
        StopGameCommand = ReactiveCommand.Create(_gmlManager.Gameloader.ForceStop);
        CancelLaunchCommand = ReactiveCommand.Create(() => _launchCancellation?.Cancel());

        BackendIsActive = !_backendChecker.IsOffline;

        RxApp.MainThreadScheduler.Schedule(LoadData);
    }
    [Reactive] public bool IsModsButtonVisible { get; private set; }

    public new string Title => LocalizationService.GetString(ResourceKeysDictionary.MainPageTitle);

    public ICommand GoProfileCommand { get; set; }
    public ICommand GoModsCommand { get; set; }
    public ICommand LogoutCommand { get; set; }
    public ICommand PlayCommand { get; set; }
    public ICommand StopGameCommand { get; }
    [Reactive] public bool IsGameRunning { get; private set; }
    private LaunchStage? _stage;

    public ICommand CancelLaunchCommand { get; }
    private CancellationTokenSource? _launchCancellation;
    public ICommand GoSettingsCommand { get; set; }
    public ICommand HomeCommand { get; set; }
    public ListViewModel ListViewModel { get; } = new();
    public ILauncherUser User { get; }
    public bool BackendIsActive { get; }

    [Reactive] public string LoadingPercentage { get; set; } = string.Empty;
    [Reactive] public int? MaxCount { get; set; }
    [Reactive] public int? LoadedCount { get; set; }

    [Reactive] public string? Headline { get; set; }

    [Reactive] public string? Description { get; set; }

    [Reactive] public string? LoadingSpeed { get; set; }

    [Reactive] public bool IsProcessing { get; set; }

    [Reactive] public ObservableCollection<NewsReadDto> News { get; set; } = [];

    private async void LoadProfilesAsync(bool eventInfo)
    {
        try
        {
            await LoadProfiles();
        }
        catch (Exception exception)
        {
            SentrySdk.CaptureException(exception);
        }
    }

    private void OnProfileChanged(ProfileReadDto? profile)
    {
        SaveSelectedServer(profile);
        UpdateModsButtonVisibility(profile);
    }
    private void UpdateModsButtonVisibility(ProfileReadDto? profile)
    {
        if (profile is null)
        {
            IsModsButtonVisible = false;
            return;
        }

        var keywords = new[]
        {
            nameof(GameLoader.Forge),
            nameof(GameLoader.Fabric),
            nameof(GameLoader.Quilt),
            nameof(GameLoader.NeoForge)
        };

        var profileName = profile.Name.ToLowerInvariant();
        var gameVersion = profile.GameVersion?.ToLowerInvariant() ?? string.Empty;
        var launchVersion = profile.LaunchVersion?.ToLowerInvariant() ?? string.Empty;

        IsModsButtonVisible = keywords.Any(keyword =>
            profileName.Contains(keyword, StringComparison.CurrentCultureIgnoreCase) ||
            gameVersion.Contains(keyword, StringComparison.CurrentCultureIgnoreCase) ||
            launchVersion.Contains(keyword, StringComparison.CurrentCultureIgnoreCase));
    }

    private async void SaveSelectedServer(ProfileReadDto? profile)
    {
        if (profile != null)
            await _storageService.SetAsync(StorageConstants.LastSelectedProfileName, profile.Name);
    }

    private Task OnLogout(CancellationToken arg)
    {
        return Dispatcher.UIThread.InvokeAsync(async () =>
        {
            await _storageService.SetAsync<IUser?>(StorageConstants.User, null);
            _mainViewModel.Router.Navigate.Execute(new LoginPageViewModel(_mainViewModel, _onClosed));
        });
    }

    private async Task StartGame()
    {
        using var tokenSource = new CancellationTokenSource();
        _launchCancellation = tokenSource;
        ResetProgress();
        IsProcessing = true;
        try
        {
            await new LaunchProgress().RunAsync(_gmlManager, RxApp.MainThreadScheduler, RenderProgress,
                () => LaunchGame(tokenSource.Token));
        }
        finally
        {
            _launchCancellation = null;
            _stage = null;
            IsGameRunning = false;
            IsProcessing = false;
            Headline = Description = string.Empty;
            ResetProgress();
            _mainViewModel._gameLaunched.OnNext(false);
        }
    }

    private void ResetProgress()
    {
        LoadingPercentage = string.Empty;
        MaxCount = LoadedCount = null;
        LoadingSpeed = string.Empty;
    }

    private void RenderProgress(LaunchProgress progress)
    {
        IsProcessing = progress.IsProcessing;
        IsGameRunning = progress.Stage == LaunchStage.Running;
        _stage = progress.Stage;
        MaxCount = progress.Maximum;
        LoadedCount = progress.Loaded;
        LoadingPercentage = progress.VisiblePercentage;
        if (_stage != LaunchStage.Downloading) LoadingSpeed = string.Empty;
        if (!IsProcessing || _stage is not { } stage) return;

        Headline = LocalizationService.GetString(stage >= LaunchStage.CreatingProcess
            ? ResourceKeysDictionary.Launching : ResourceKeysDictionary.Updating);
        Description = LocalizationService.GetString(stage.ToString());
        if (progress.VisibleCount != null) Description += $" · {progress.VisibleCount}";
    }

    private async Task LaunchGame(CancellationToken cancellationToken)
    {
        using var disposable = new CompositeDisposable();
        try
        {
            var profileInfo = await GetProfileInfo(cancellationToken);
            var scheduler = RxApp.MainThreadScheduler;
            _gmlManager.DownloadedBytesDelta.Buffer(TimeSpan.FromSeconds(1)).ObserveOn(scheduler)
                .Subscribe(list =>
                {
                    if (_stage != LaunchStage.Downloading) return;
                    var total = list.Sum();
                    LoadingSpeed = total > 0 ? $"{FormatBytes(total)}/s" : string.Empty;
                }).DisposeWith(disposable);
            _gmlManager.Gameloader.GameLaunched.ObserveOn(scheduler)
                .Subscribe(_ => _mainViewModel._gameLaunched.OnNext(true)).DisposeWith(disposable);

            var online = !_backendChecker.IsOffline;
            await Task.Run(() => _gmlManager.Gameloader.StartGameAsync(profileInfo, online, cancellationToken),
                cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // The user cancelled launch preparation.
        }
        catch (GmlUnauthorizedException)
        {
            await OnLogout(CancellationToken.None);
        }
        catch (UnauthorizedAccessException exception)
        {
            // Filesystem errors (locked/read-only files) are not session problems:
            // report them instead of logging the user out.
            ShowError(ResourceKeysDictionary.Error, string.Join(". ", exception.Message));
            SentrySdk.CaptureException(exception);
            Console.WriteLine(exception);
        }
        catch (ProfileNotLoadedException exception)
        {
            ShowError(ResourceKeysDictionary.Error,
                LocalizationService.GetString(ResourceKeysDictionary.ProfileNotConfigured));
            SentrySdk.CaptureException(exception);
            Console.WriteLine(exception);
        }
        catch (FileNotFoundException exception)
        {
            ShowError(ResourceKeysDictionary.Error,
                LocalizationService.GetString(ResourceKeysDictionary.JavaNotFound));
            SentrySdk.CaptureException(exception);
            Console.WriteLine(exception);
        }
        catch (IOException ioException) when (_systemService.IsDiskFull(ioException))
        {
            ShowError(ResourceKeysDictionary.Error,
                LocalizationService.GetString(ResourceKeysDictionary.IsDiskFull));

            SentrySdk.CaptureException(ioException);
            Console.WriteLine(ioException);
        }
        catch (MinecraftException exception)
        {
            _logHandler.RecentLogs.Clear();
            ShowError(ResourceKeysDictionary.Error,
                LocalizationService.GetString(SystemConstants.MinecraftExceptionStartException));

            SentrySdk.CaptureException(exception);
        }
        catch (TaskCanceledException exception)
        {
            ShowError(ResourceKeysDictionary.Error,
                LocalizationService.GetString(SystemConstants.MinecraftExceptionStartException));

            SentrySdk.CaptureException(exception);
            Console.WriteLine(exception);
            _logHandler.RecentLogs.Clear();
        }
        catch (Exception exception)
        {
            ShowError(ResourceKeysDictionary.Error, string.Join(". ", exception.Message));

            SentrySdk.CaptureException(exception);
            Console.WriteLine(exception);
        }
        finally
        {
            if (!_backendChecker.IsOffline)
                UpdatePresence(LocalizationService.GetString(ResourceKeysDictionary.DefaultDRpcText));
        }
    }

    private async Task<ResponseMessage<ProfileReadInfoDto?>?> GetProfileInfo(CancellationToken cancellationToken)
    {
        var selectedProfile = ListViewModel.SelectedProfile ?? throw new ProfileNotLoadedException();
        Headline = LocalizationService.GetString(ResourceKeysDictionary.Updating);
        Description = LocalizationService.GetString(ResourceKeysDictionary.UpdatingDescription);

        if (!_backendChecker.IsOffline)
        {
            UpdatePresence(
                $"{LocalizationService.GetString(ResourceKeysDictionary.PlayDRpcText)} \"{selectedProfile.DisplayName}\"");
        }

        var settings = await _storageService.GetAsync<SettingsInfo>(StorageConstants.Settings) ?? SettingsInfo.Default;

        var localProfile = new ProfileCreateInfoDto
        {
            ProfileName = selectedProfile.Name,
            RamSize = CalculateRecommendedRam(settings, selectedProfile),
            IsFullScreen = settings.FullScreen,
            OsType = ((int)_systemService.GetOsType()).ToString(),
            OsArchitecture = _systemService.GetOsArchitecture(),
            UserAccessToken = User.AccessToken,
            UserName = User.Name,
            UserUuid = User.Uuid,
            WindowWidth = settings.GameWidth,
            WindowHeight = settings.GameHeight
        };

        ResponseMessage<ProfileReadInfoDto?>? profileInfo;

        cancellationToken.ThrowIfCancellationRequested();
        if (_backendChecker.IsOffline)
        {
            profileInfo = await _gmlManager.GetProfileInfoOffline(localProfile);
        }
        else
        {
            profileInfo = await _gmlManager.GetProfileInfo(localProfile, cancellationToken);
        }

        return profileInfo;
    }

    private int CalculateRecommendedRam(SettingsInfo settings, ProfileReadDto selectedProfile)
    {
        var maxRam = (int)_systemService.GetMaxRam();
        var recommendedRam = settings.IsDynamicRam ? selectedProfile.RecommendedRam : Convert.ToInt32(settings.RamValue);

        var minValue = Math.Min(recommendedRam, maxRam);

        return minValue == 0 && selectedProfile.RecommendedRam == 0 ? 512 : minValue;
    }

    private static string FormatBytes(long bytes)
    {
        const int scale = 1024;
        string[] orders = ["B", "KB", "MB", "GB", "TB"];
        double max = bytes;
        int order = 0;
        while (max >= scale && order < orders.Length - 1)
        {
            order++;
            max /= scale;
        }
        return string.Format(System.Globalization.CultureInfo.InvariantCulture, "{0:0.##} {1}", max, orders[order]);
    }

    private readonly SemaphoreSlim _presenceLock = new(1, 1);

    private void UpdatePresence(string state)
    {
        _ = Task.Run(async () =>
        {
            await _presenceLock.WaitAsync();
            try
            {
                await _gmlManager.UpdateDiscordRpcState(state);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Trace.WriteLine($"Discord RPC: {ex.GetType().Name}");
            }
            finally
            {
                _presenceLock.Release();
            }
        });
    }

    private async void KillGameProcess(bool isClosed)
    {
        try
        {
            _gmlManager.Gameloader.ForceStop();
        }
        catch (Exception exception)
        {
            SentrySdk.CaptureException(exception);
        }
    }

    private async void LoadData()
    {
        try
        {
            await LoadProfiles();
            await LoadNews();

            if (!_backendChecker.IsOffline)
            {
                UpdatePresence(
                    LocalizationService.GetString(ResourceKeysDictionary.DefaultDRpcText));
            }
        }
        catch (TaskCanceledException exception)
        {
            SentrySdk.CaptureException(exception);
            Console.WriteLine(exception);
            await Reconnect();
        }
        catch (HttpRequestException exception)
        {
            SentrySdk.CaptureException(exception);
            Console.WriteLine(exception);
            await Reconnect();
        }
        catch (Exception exception)
        {
            SentrySdk.CaptureException(exception);
        }
    }

    private async Task LoadNews()
    {
        try
        {
            if (_backendChecker.IsOffline)
            {
                News =
                [
                    new NewsReadDto
                    {
                        Title = LocalizationService.GetString(ResourceKeysDictionary.NewsOffline),
                        Content =
                            $"<div style='text-align: center; margin-top: 100 px; margin-bottom: 100 px;'>{LocalizationService.GetString(ResourceKeysDictionary.NewsOffline)}</div>",
                        Date = null,
                        Type = NewsListenerType.Custom
                    }
                ];
                return;
            }

            var news = await _gmlManager.GetNews();

            if (news.Data?.Count == 0)
            {
                News =
                [
                    new NewsReadDto
                    {
                        Title = LocalizationService.GetString(ResourceKeysDictionary.NewsEmptyTitle),
                        Content =
                            $"<div style='text-align: center; margin-top: 100 px; margin-bottom: 100 px;'>{LocalizationService.GetString(ResourceKeysDictionary.NewsEmptyContent)}</div>",
                        Date = null,
                        Type = NewsListenerType.Custom
                    }
                ];
            }
            else
            {
                News = new ObservableCollection<NewsReadDto>(news.Data ?? []);
            }
            ;
        }
        catch (Exception e)
        {
            Console.WriteLine(e);
        }
    }

    private async Task LoadProfiles()
    {
        // A live access change can overtake the initial request.
        var request = ++_profileRequest;
        try
        {
            var response = _backendChecker.IsOffline
                ? await _gmlManager.GetOfflineProfiles()
                : await _gmlManager.GetProfiles(User.AccessToken);

            var profiles = response.Data;
            var preferredName = ListViewModel.SelectedProfile?.Name;
            if (profiles is { Count: > 0 } && preferredName == null)
                preferredName = await _storageService.GetAsync<string>(StorageConstants.LastSelectedProfileName);

            if (request == _profileRequest)
                ListViewModel.SetProfiles(profiles, preferredName);
        }
        catch
        {
            if (request != _profileRequest)
                return;

            ListViewModel.SetProfiles(null);
            throw;
        }
    }

    private async Task Reconnect()
    {
        _mainViewModel.Manager
            .CreateMessage()
            .Accent("#F15B19")
            .Background("#111111")
            .HasHeader(LocalizationService.GetString(ResourceKeysDictionary.LostConnection))
            .HasMessage(LocalizationService.GetString(ResourceKeysDictionary.Reconnecting))
            .WithOverlay(new ProgressBar
            {
                VerticalAlignment = VerticalAlignment.Bottom,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                Height = 2,
                BorderThickness = new Thickness(0),
                Foreground = new SolidColorBrush(Color.FromArgb(128, 255, 255, 255)),
                Background = Brushes.Transparent,
                IsIndeterminate = true,
                IsHitTestVisible = false
            })
            .Dismiss()
            .WithDelay(TimeSpan.FromSeconds(5))
            .Queue();

        await Task.Delay(TimeSpan.FromSeconds(5));

        LoadData();
    }
}
