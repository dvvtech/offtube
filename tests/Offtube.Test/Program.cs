using System.Text;
using Offtube.Test;

Console.OutputEncoding = Encoding.UTF8;

// Использование:
//   Offtube.Test.exe <url> [каталог_вывода] [формат_аудио] [cookies.txt | браузер]
// Если url не передан — запросим в консоли.

string? url = args.Length > 0 ? args[0] : null;
if (string.IsNullOrWhiteSpace(url))
{
    Console.Write("Введите ссылку на видео: ");
    url = Console.ReadLine()?.Trim();
}

if (string.IsNullOrWhiteSpace(url))
{
    Console.WriteLine("Ссылка не указана.");
    return 1;
}

var outputDirectory = args.Length > 1
    ? args[1]
    : Path.Combine(Directory.GetCurrentDirectory(), "downloads");

var audioFormat = args.Length > 2 ? args[2] : "mp3";
var cookies = args.Length > 3 ? args[3] : null;

try
{
    var downloader = new AudioDownloader();

    Console.WriteLine($"yt-dlp: {AudioDownloader.FindYtDlp()}");
    var defaultCookies = FindDefaultCookiesDisplay(cookies);
    Console.WriteLine($"Cookies: {defaultCookies ?? "не используются"}");
    Console.WriteLine($"Загрузка аудио ({audioFormat}): {url}");
    Console.WriteLine($"Каталог: {Path.GetFullPath(outputDirectory)}");
    Console.WriteLine();

    var filePath = await downloader.DownloadAudioAsync(
        url,
        outputDirectory,
        audioFormat,
        cookies: cookies,
        onOutput: line => Console.WriteLine(line));

    var fileInfo = new FileInfo(filePath);
    Console.WriteLine();
    Console.WriteLine($"Готово: {fileInfo.FullName}");
    Console.WriteLine($"Размер: {fileInfo.Length:N0} байт");
    return 0;
}
catch (Exception ex)
{
    Console.Error.WriteLine($"Ошибка: {ex.Message}");
    if (ex.Message.Contains("Sign in to confirm", StringComparison.OrdinalIgnoreCase))
    {
        Console.Error.WriteLine();
        Console.Error.WriteLine("YouTube требует авторизацию. Положите cookies.txt (формат Netscape) в каталог тестового проекта");
        Console.Error.WriteLine("или укажите его 4-м аргументом / переменной окружения OFFTUBE_COOKIES.");
    }
    return 1;
}

static string? FindDefaultCookiesDisplay(string? explicitCookies)
{
    if (!string.IsNullOrWhiteSpace(explicitCookies))
        return explicitCookies;
    return AudioDownloader.FindDefaultCookies();
}
