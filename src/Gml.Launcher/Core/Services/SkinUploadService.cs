using System;
using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Threading.Tasks;

namespace Gml.Launcher.Core.Services;

public class SkinUploadService : ISkinUploadService
{
    private readonly HttpClient _httpClient;
    private readonly string _baseUrl;

    public SkinUploadService(string baseUrl = "https://launcher.artembay.ru")
    {
        _httpClient = new HttpClient
        {
            Timeout = TimeSpan.FromMinutes(5) // Таймаут для загрузки
        };
        _baseUrl = baseUrl.TrimEnd('/');
    }

    /// Загружает скин на сервер
    public async Task<bool> UploadSkinAsync(string skinFilePath, string uuid, string authToken)
    {
        if (!File.Exists(skinFilePath))
        {
            throw new FileNotFoundException("Файл скина не найден", skinFilePath);
        }

        // Проверка размера файла (макс 1MB)
        var fileInfo = new FileInfo(skinFilePath);
        if (fileInfo.Length > 1024 * 1024)
        {
            throw new InvalidOperationException("Размер файла скина не должен превышать 1MB");
        }

        await using var fileStream = File.OpenRead(skinFilePath);
        var fileName = Path.GetFileName(skinFilePath);

        return await UploadSkinAsync(fileStream, fileName, uuid, authToken);
    }

    /// Загружает скин на сервер из потока
    public async Task<bool> UploadSkinAsync(Stream skinStream, string fileName, string uuid, string authToken)
    {
        return await UploadSkinAsync(skinStream, fileName, uuid, authToken, "default", null);
    }

    public async Task<bool> UploadSkinAsync(Stream skinStream, string fileName, string uuid, string authToken, string model, string? login)
    {
        try
        {
            using var content = new MultipartFormDataContent();

            // Добавляем файл текстуры (поле "Texture")
            var streamContent = new StreamContent(skinStream);
            streamContent.Headers.ContentType = new MediaTypeHeaderValue("image/png");
            content.Add(streamContent, "texture", fileName);

            // Добавляем модель скина (default или slim)
            content.Add(new StringContent(model), "model");

            if (!string.IsNullOrEmpty(login))
            {
                content.Add(new StringContent(login), "nickname");
            }

            var url = $"{_baseUrl}/skin/api/skins/upload";

            var request = new HttpRequestMessage(HttpMethod.Post, url)
            {
                Content = content
            };

            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", authToken);

            var response = await _httpClient.SendAsync(request);

        if (!response.IsSuccessStatusCode)
            {
                var errorContent = await response.Content.ReadAsStringAsync();
                Console.WriteLine($"Ошибка сервера: {response.StatusCode} - {errorContent}");
            }

            return response.IsSuccessStatusCode;
        }
        catch (HttpRequestException ex)
        {
            Console.WriteLine($"Ошибка сети при загрузке скина: {ex.Message}");
            return false;
        }
        catch (TaskCanceledException ex)
        {
            Console.WriteLine($"Превышено время ожидания загрузки скина: {ex.Message}");
            return false;
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Неожиданная ошибка при загрузке скина: {ex.Message}");
            return false;
        }
    }

    /// <summary>
    /// Загружает плащ на сервер
    /// </summary>
    public async Task<bool> UploadCapeAsync(string capeFilePath, string uuid, string authToken)
    {
        if (!File.Exists(capeFilePath))
        {
            throw new FileNotFoundException("Файл плаща не найден", capeFilePath);
        }

        var fileInfo = new FileInfo(capeFilePath);
        if (fileInfo.Length > 1024 * 1024)
        {
            throw new InvalidOperationException("Размер файла плаща не должен превышать 1MB");
        }

        try
        {
            await using var fileStream = File.OpenRead(capeFilePath);
            using var content = new MultipartFormDataContent();

            var streamContent = new StreamContent(fileStream);
            streamContent.Headers.ContentType = new MediaTypeHeaderValue("image/png");
            content.Add(streamContent, "cape", Path.GetFileName(capeFilePath));

            var url = $"{_baseUrl}/api/skins/cape/{uuid}";

            var request = new HttpRequestMessage(HttpMethod.Post, url)
            {
                Content = content
            };

            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", authToken);

            var response = await _httpClient.SendAsync(request);

            if (!response.IsSuccessStatusCode)
            {
                var errorContent = await response.Content.ReadAsStringAsync();
                Console.WriteLine($"Ошибка сервера: {response.StatusCode} - {errorContent}");
            }

            return response.IsSuccessStatusCode;
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Ошибка при загрузке плаща: {ex.Message}");
            return false;
        }
    }

    /// <summary>
    /// Удаляет скин игрока
    /// </summary>
    public async Task<bool> DeleteSkinAsync(string uuid, string authToken)
    {
        try
        {
            var url = $"{_baseUrl}/api/skins/{uuid}";

            var request = new HttpRequestMessage(HttpMethod.Delete, url);
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", authToken);

            var response = await _httpClient.SendAsync(request);

            if (!response.IsSuccessStatusCode)
            {
                var errorContent = await response.Content.ReadAsStringAsync();
                Console.WriteLine($"Ошибка сервера: {response.StatusCode} - {errorContent}");
            }

            return response.IsSuccessStatusCode;
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Ошибка при удалении скина: {ex.Message}");
            return false;
        }
    }

    /// <summary>
    /// Получает URL скина игрока с токеном авторизации
    /// </summary>
    public async Task<string?> GetSkinUrlAsync(string login, string authToken)
    {
        try
        {
            // Формируем URL для получения скина
            var url = $"{_baseUrl}/api/v1/integrations/texture/skins/{login}";

            var request = new HttpRequestMessage(HttpMethod.Get, url);
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", authToken);

            var response = await _httpClient.SendAsync(request);

            if (response.IsSuccessStatusCode)
            {
                // Добавляем timestamp для обхода кеша
                var timestamp = DateTime.UtcNow.Ticks;
                return $"{url}?t={timestamp}";
            }
            else
            {
                var errorContent = await response.Content.ReadAsStringAsync();
                Console.WriteLine($"Ошибка получения скина: {response.StatusCode} - {errorContent}");
                return null;
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Ошибка при получении URL скина: {ex.Message}");
            return null;
        }
    }

    public void Dispose()
    {
        _httpClient?.Dispose();
    }
}
