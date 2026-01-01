using System.IO;
using System.Threading.Tasks;

namespace Gml.Launcher.Core.Services;

public interface ISkinUploadService
{
    /// <summary>
    /// Загружает скин на сервер
    /// </summary>
    /// <param name="skinFilePath">Путь к файлу скина</param>
    /// <param name="uuid">UUID игрока</param>
    /// <param name="authToken">Токен авторизации</param>
    /// <returns>True если загрузка успешна</returns>
    Task<bool> UploadSkinAsync(string skinFilePath, string uuid, string authToken);
    
    /// <summary>
    /// Загружает скин на сервер из потока
    /// </summary>
    /// <param name="skinStream">Поток с данными скина</param>
    /// <param name="fileName">Имя файла</param>
    /// <param name="uuid">UUID игрока</param>
    /// <param name="authToken">Токен авторизации</param>
    /// <returns>True если загрузка успешна</returns>
    Task<bool> UploadSkinAsync(Stream skinStream, string fileName, string uuid, string authToken);
    
    /// <summary>
    /// Загружает скин на сервер с указанием модели и логина
    /// </summary>
    /// <param name="skinStream">Поток с данными скина</param>
    /// <param name="fileName">Имя файла</param>
    /// <param name="uuid">UUID игрока</param>
    /// <param name="authToken">Токен авторизации</param>
    /// <param name="model">Модель скина: "default" или "slim"</param>
    /// <param name="login">Логин игрока</param>
    /// <returns>True если загрузка успешна</returns>
    Task<bool> UploadSkinAsync(Stream skinStream, string fileName, string uuid, string authToken, string model, string? login);
    
    /// <summary>
    /// Загружает плащ на сервер
    /// </summary>
    /// <param name="capeFilePath">Путь к файлу плаща</param>
    /// <param name="uuid">UUID игрока</param>
    /// <param name="authToken">Токен авторизации</param>
    /// <returns>True если загрузка успешна</returns>
    Task<bool> UploadCapeAsync(string capeFilePath, string uuid, string authToken);
    
    /// <summary>
    /// Удаляет скин игрока
    /// </summary>
    /// <param name="uuid">UUID игрока</param>
    /// <param name="authToken">Токен авторизации</param>
    /// <returns>True если удаление успешно</returns>
    Task<bool> DeleteSkinAsync(string uuid, string authToken);
    
    /// <summary>
    /// Получает URL скина игрока
    /// </summary>
    /// <param name="login">Логин игрока</param>
    /// <param name="authToken">Токен авторизации</param>
    /// <returns>URL скина с токеном для обхода кеша</returns>
    Task<string?> GetSkinUrlAsync(string login, string authToken);
}
