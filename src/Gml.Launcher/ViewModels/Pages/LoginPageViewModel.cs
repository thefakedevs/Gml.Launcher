using System;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Reactive.Concurrency;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Input;
using Avalonia.Media.Imaging;
using GamerVII.Notification.Avalonia;
using Gml.Client;
using Gml.Client.Interfaces;
using Gml.Client.Models;
using Gml.Launcher.Assets;
using Gml.Launcher.Core.Exceptions;
using Gml.Launcher.Core.Services;
using Gml.Launcher.ViewModels.Base;
using QRCoder;
using ReactiveUI;
using ReactiveUI.Fody.Helpers;
using Sentry;
using Splat;

namespace Gml.Launcher.ViewModels.Pages;

public class LoginPageViewModel : PageViewModelBase
{
    private readonly IGmlClientManager _gmlClientManager;
    private readonly IObservable<bool> _onClosed;
    private readonly MainWindowViewModel _screen;
    private readonly IBackendChecker _backendChecker;
    private readonly IStorageService _storageService;
    private readonly ISystemService _systemService;
    private bool _isProcessing;

    // Токен отмены для цикла опроса (polling)
    private CancellationTokenSource? _pollingCts;

    // URL для авторизации (для открытия в браузере)
    private string? _authUrl;

    // deliveryTarget для polling
    private string? _deliveryTarget;

    // Флаг что авторизация подготовлена
    private bool _isAuthPrepared;

    internal LoginPageViewModel(IScreen screen,
        IObservable<bool> onClosed,
        IGmlClientManager? gmlClientManager = null,
        IStorageService? storageService = null,
        ISystemService? systemService = null,
        IBackendChecker? backendChecker = null,
        ILocalizationService? localizationService = null) : base(screen, localizationService)
    {
        _screen = (MainWindowViewModel)screen;
        _onClosed = onClosed;

        _storageService = storageService
                          ?? Locator.Current.GetService<IStorageService>()
                          ?? throw new ServiceNotFoundException(typeof(IStorageService));

        _systemService = systemService
                         ?? Locator.Current.GetService<ISystemService>()
                         ?? throw new ServiceNotFoundException(typeof(IStorageService));

        _gmlClientManager = gmlClientManager
                            ?? Locator.Current.GetService<IGmlClientManager>()
                            ?? throw new ServiceNotFoundException(typeof(IGmlClientManager));

        _backendChecker = backendChecker
                          ?? Locator.Current.GetService<IBackendChecker>()
                          ?? throw new ServiceNotFoundException(typeof(IBackendChecker));

        _screen.OnClosed.Subscribe(DisposeConnections);

        LoginCommand = ReactiveCommand.CreateFromTask(OnAuth);

        // Команда отмены входа (кнопка "Назад" или "Отмена" в UI, если есть)
        CancelAuthCommand = ReactiveCommand.Create(CancelPolling);

        // Команда для открытия ссылки в браузере
        OpenInBrowserCommand = ReactiveCommand.Create(OpenAuthInBrowser);

        // Команда для показа QR-кода
        ShowQrCodeCommand = ReactiveCommand.CreateFromTask(OnShowQrCode);

        RxApp.MainThreadScheduler.Schedule(CheckAuth);

        // Подготавливаем авторизацию при загрузке страницы
        RxApp.MainThreadScheduler.Schedule(PrepareAuthOnLoad);
    }

    [Reactive] public bool Is2FaVisible { get; set; }
    [Reactive] public bool IsWaitingForBrowserAuth { get; set; }
    [Reactive] public bool IsShowingQrCode { get; set; }
    [Reactive] public Bitmap? QrCodeImage { get; set; }

    public string? AuthUrl
    {
        get => _authUrl;
        private set => this.RaiseAndSetIfChanged(ref _authUrl, value);
    }

    public bool IsProcessing
    {
        get => _isProcessing;
        set
        {
            this.RaiseAndSetIfChanged(ref _isProcessing, value);
            this.RaisePropertyChanged(nameof(IsNotProcessing));
        }
    }

    public bool IsNotProcessing => !_isProcessing;

    public bool BackendIsActive => !_backendChecker.IsOffline;

    public ICommand LoginCommand { get; set; }
    public ICommand CancelAuthCommand { get; set; }
    public ICommand OpenInBrowserCommand { get; set; }
    public ICommand ShowQrCodeCommand { get; set; }

    public void NotifyAuthUrlCopied()
    {
        ShowSuccess(ResourceKeysDictionary.Success,
            "Ссылка для авторизации скопирована в буфер обмена");
    }

    private void OpenAuthInBrowser()
    {
        // Возвращаемся на начальный экран (скрываем QR-код)
        // Отменяем текущий polling
        _pollingCts?.Cancel();
        _pollingCts?.Dispose();
        _pollingCts = null;

        IsShowingQrCode = false;
        IsWaitingForBrowserAuth = false;
        IsProcessing = false;
        QrCodeImage = null;

        // Перезапускаем подготовку авторизации
        _isAuthPrepared = false;
        AuthUrl = null;
        _deliveryTarget = null;
        RxApp.MainThreadScheduler.Schedule(PrepareAuthOnLoad);
    }

    private async void PrepareAuthOnLoad()
    {
        if (_isAuthPrepared) return;

        try
        {
            var authHost = ResourceKeysDictionary.AuthHost;

            using var httpClient = new HttpClient();
            var requestBody = new { deliveryMethod = "polling" };
            var jsonContent = JsonSerializer.Serialize(requestBody);
            var content = new StringContent(jsonContent, Encoding.UTF8, "application/json");

            var prepareUrl = $"{authHost.TrimEnd('/')}/api/auth/prepare";
            var response = await httpClient.PostAsync(prepareUrl, content);
            response.EnsureSuccessStatusCode();

            var responseContent = await response.Content.ReadAsStringAsync();

            // Извлекаем deliveryTarget для поллинга
            using var doc = JsonDocument.Parse(responseContent);
            if (doc.RootElement.TryGetProperty("deliveryTarget", out var targetElement))
            {
                _deliveryTarget = targetElement.GetString()
                                 ?? throw new InvalidOperationException("deliveryTarget is null");
            }
            else
            {
                throw new InvalidOperationException("deliveryTarget not found in response");
            }

            // Формируем URL
            var responseBytes = Encoding.UTF8.GetBytes(responseContent);
            var base64Encoded = Convert.ToBase64String(responseBytes);
            var authUrl = $"{authHost.TrimEnd('/')}/auth?polling={Uri.EscapeDataString(base64Encoded)}";
            AuthUrl = authUrl;

            // Генерируем QR-код заранее
            using var qrGenerator = new QRCodeGenerator();
            var qrCodeData = qrGenerator.CreateQrCode(authUrl, QRCodeGenerator.ECCLevel.Q);
            using var qrCode = new PngByteQRCode(qrCodeData);
            var qrCodeBytes = qrCode.GetGraphic(10);

            using var stream = new MemoryStream(qrCodeBytes);
            QrCodeImage = new Bitmap(stream);

            _isAuthPrepared = true;
            Debug.WriteLine($"Auth prepared. URL: {_authUrl}");
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"Failed to prepare auth: {ex.Message}");
            // Повторим попытку через 3 секунды
            await Task.Delay(3000);
            RxApp.MainThreadScheduler.Schedule(PrepareAuthOnLoad);
        }
    }

    private async Task OnShowQrCode(CancellationToken arg)
    {
        try
        {
            if (!_isAuthPrepared || string.IsNullOrEmpty(_deliveryTarget))
            {
                // Авторизация ещё не подготовлена, ждём
                IsProcessing = true;
                while (!_isAuthPrepared && !arg.IsCancellationRequested)
                {
                    await Task.Delay(100, arg);
                }
                IsProcessing = false;

                if (arg.IsCancellationRequested || !_isAuthPrepared) return;
            }

            // Отменяем старый polling и запускаем новый
            _pollingCts?.Cancel();
            _pollingCts?.Dispose();
            _pollingCts = new CancellationTokenSource();

            IsShowingQrCode = true;
            IsWaitingForBrowserAuth = false;
            IsProcessing = false;

            _ = PollAuthenticationAsync(_deliveryTarget!, _pollingCts.Token);
        }
        catch (Exception exception)
        {
            HandleAuthError(exception);
        }
    }

    private void DisposeConnections(bool isClosed)
    {
        CancelPolling();
        _gmlClientManager.Dispose();
    }

    private void CancelPolling()
    {
        _pollingCts?.Cancel();
        _pollingCts?.Dispose();
        _pollingCts = null;
        IsWaitingForBrowserAuth = false;
        IsShowingQrCode = false;
        IsProcessing = false;
    }

    private async void CheckAuth()
    {
        var authUser = await _storageService.GetAsync<AuthLauncherUser>(StorageConstants.User);

        if (authUser is { IsAuth: true } && authUser.ExpiredDate > DateTime.Now)
        {
            await FinalizeLogin(authUser);
        }
    }

    private async Task FinalizeLogin(AuthLauncherUser authUser)
    {
        // Переход в UI
        _screen.Router.Navigate.Execute(new OverviewPageViewModel(_screen, authUser, _onClosed));
        // Подключение сокетов
        await _gmlClientManager.OpenServerConnection(authUser);
    }

    private async Task OnAuth(CancellationToken arg)
    {
        try
        {
            if (!_isAuthPrepared || string.IsNullOrEmpty(_deliveryTarget) || string.IsNullOrEmpty(_authUrl))
            {
                // Авторизация ещё не подготовлена, ждём
                IsProcessing = true;
                while (!_isAuthPrepared && !arg.IsCancellationRequested)
                {
                    await Task.Delay(100, arg);
                }
                IsProcessing = false;

                if (arg.IsCancellationRequested || !_isAuthPrepared) return;
            }

            Debug.WriteLine($"Auth URL: {_authUrl}");

            // Открываем браузер
            Process.Start(new ProcessStartInfo
            {
                FileName = _authUrl,
                UseShellExecute = true
            });

            IsWaitingForBrowserAuth = true;
            IsShowingQrCode = false;
            IsProcessing = false;

            // Запускаем Long Polling
            _pollingCts?.Cancel();
            _pollingCts?.Dispose();
            _pollingCts = new CancellationTokenSource();

            _ = PollAuthenticationAsync(_deliveryTarget!, _pollingCts.Token);
        }
        catch (Exception exception)
        {
            HandleAuthError(exception);
        }
    }

    private async Task PollAuthenticationAsync(string deliveryTarget, CancellationToken token)
    {
        using var httpClient = new HttpClient();

        // Увеличиваем таймаут клиента, так как сервер держит соединение 30 секунд.
        // Ставим 40, чтобы клиент не разорвал соединение раньше сервера.
        httpClient.Timeout = TimeSpan.FromSeconds(40);

        var authHost = ResourceKeysDictionary.AuthHost;
        var pollUrl = $"{authHost.TrimEnd('/')}/api/auth/poll/{deliveryTarget}";

        try
        {
            while (!token.IsCancellationRequested)
            {
                try
                {
                    // Long polling запрос
                    var response = await httpClient.GetAsync(pollUrl, token);

                    var content = await response.Content.ReadAsStringAsync(token);

                    // Десериализация ответа с учетом регистра (case-insensitive)
                    var pollResult = JsonSerializer.Deserialize<AuthPollResponse>(content, new JsonSerializerOptions
                    {
                        PropertyNameCaseInsensitive = true
                    });

                    if (pollResult == null)
                    {
                        await Task.Delay(1000, token);
                        continue;
                    }

                    switch (pollResult.Status)
                    {
                        case "pending":
                            await Task.Delay(500, token);
                            break;

                        case "success":
                            // Получаем HWID (Hardware ID), так как метод Auth требует 3 аргумента:
                            // 1. Логин (UUID)
                            // 2. Пароль (Токен)
                            // 3. HWID
                            var hwid = _systemService.GetHwid();

                            // Проверяем данные перед отправкой (защита от null)
                            var login = pollResult.Id ?? string.Empty;
                            var password = pollResult.AccessToken ?? string.Empty;

                            // Метод Auth возвращает кортеж (User, Message, Details)
                            // Мы извлекаем объект user из первого элемента кортежа
                            var authResult = await _gmlClientManager.Auth(login, password, hwid);
                            var user = authResult.User; // Получаем IUser из кортежа

                            var authUser = new AuthLauncherUser
                            {
                                Name = user.Name,
                                Uuid = user.Uuid,
                                AccessToken = user.AccessToken,  // Сессионный токен от GML
                                IsAuth = true,
                                ExpiredDate = DateTime.Now.AddDays(30)
                            };

                            // Сохраняем и входим
                            await _storageService.SetAsync(StorageConstants.User, authUser);

                            RxApp.MainThreadScheduler.Schedule(async () =>
                            {
                                IsWaitingForBrowserAuth = false;
                                await FinalizeLogin(authUser);
                            });
                            return; // Выходим из цикла

                                case "error":
                                {
                                    var reason = pollResult.Error ?? "Unknown authentication error";

                                    // Обновим ссылку для авторизации и уведомим пользователя
                                    RxApp.MainThreadScheduler.Schedule(() =>
                                    {
                                        // Сброс состояния отображения QR/ожидания
                                        IsWaitingForBrowserAuth = false;
                                        IsShowingQrCode = false;
                                        IsProcessing = false;

                                        if (_screen is { } mainView)
                                        {
                                            mainView.Manager
                                                .CreateMessage(true, "#D03E3E",
                                                    "Случилась ошибка во время аунтефикации", "Ссылка для входа обновлена\n"+reason)
                                                .Dismiss()
                                                .WithDelay(TimeSpan.FromSeconds(4))
                                                .Queue();
                                        }

                                        // Сброс подготовленных значений и инициация новой подготовки авторизации
                                        _isAuthPrepared = false;
                                        AuthUrl = null;
                                        _deliveryTarget = null;
                                        RxApp.MainThreadScheduler.Schedule(PrepareAuthOnLoad);
                                    });

                                    // Завершаем polling — новая ссылка будет подготовлена отдельно
                                    return;
                                }

                                case "expired":
                                {
                                    var reason = pollResult.Error ?? "Authentication timed out";

                                    RxApp.MainThreadScheduler.Schedule(() =>
                                    {
                                        IsWaitingForBrowserAuth = false;
                                        IsShowingQrCode = false;
                                        IsProcessing = false;

                                        if (_screen is { } mainView)
                                        {
                                            mainView.Manager
                                                .CreateMessage(true, "#D03E3E",
                                                    "Авторизация устарела", "Ссылка для входа обновлена\n"+reason)
                                                .Dismiss()
                                                .WithDelay(TimeSpan.FromSeconds(4))
                                                .Queue();
                                        }

                                        _isAuthPrepared = false;
                                        AuthUrl = null;
                                        _deliveryTarget = null;
                                        RxApp.MainThreadScheduler.Schedule(PrepareAuthOnLoad);
                                    });

                                    return;
                                }

                        default:
                            await Task.Delay(2000, token);
                            break;
                    }
                }
                catch (HttpRequestException)
                {
                    await Task.Delay(1000, token);
                }
                catch (JsonException)
                {
                    await Task.Delay(2000, token);
                }
            }
        }
        catch (OperationCanceledException)
        {
            // Отмена пользователем
        }
        catch (Exception ex)
        {
            RxApp.MainThreadScheduler.Schedule(() => HandleAuthError(ex));
        }
        finally
        {
            if (IsWaitingForBrowserAuth)
            {
                RxApp.MainThreadScheduler.Schedule(() => { IsWaitingForBrowserAuth = false; });
            }
        }
    }

    private void HandleAuthError(Exception exception)
    {
        IsWaitingForBrowserAuth = false;
        IsProcessing = false;

        if (_screen is { } mainView)
        {
            mainView.Manager
                .CreateMessage(true, "#D03E3E",
                    LocalizationService.GetString(ResourceKeysDictionary.InvalidAuthData),
                    exception.Message)
                .Dismiss()
                .WithDelay(TimeSpan.FromSeconds(3))
                .Queue();
        }

        Debug.WriteLine(exception);
        SentrySdk.CaptureException(exception);
    }

    // Вспомогательный класс для десериализации ответа API
    private class AuthPollResponse
    {
        public string Status { get; set; } = string.Empty;

        [JsonPropertyName("accessToken")]
        public string? AccessToken { get; set; }

        public string? Id { get; set; }
        public string? Username { get; set; }
        public string? Error { get; set; }
    }
}
