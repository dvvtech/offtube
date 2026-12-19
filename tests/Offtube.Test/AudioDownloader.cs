using System.Diagnostics;
using System.Text;

namespace Offtube.Test;

/// <summary>
/// Скачивает аудиодорожку по ссылке через yt-dlp.exe.
/// </summary>
public sealed class AudioDownloader
{
    private readonly string _ytDlpPath;

    public AudioDownloader(string? ytDlpPath = null)
    {
        _ytDlpPath = ytDlpPath ?? FindYtDlp();
        if (!File.Exists(_ytDlpPath))
            throw new FileNotFoundException("yt-dlp.exe не найден", _ytDlpPath);
    }

    /// <summary>
    /// Ищет yt-dlp.exe в Tools исходного проекта (поднимаясь от каталога запуска к корню решения).
    /// </summary>
    public static string FindYtDlp()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null)
        {
            var candidate = Path.Combine(dir.FullName, "src", "Offtube.Api", "Tools", "yt-dlp.exe");
            if (File.Exists(candidate))
                return candidate;
            dir = dir.Parent;
        }

        // Запасной путь по умолчанию
        return @"C:\DVV\Github2026\Offtube\offtube-back\Offtube\src\Offtube.Api\Tools\yt-dlp.exe";
    }

    /// <summary>
    /// Ищет cookies.txt по умолчанию: переменная окружения OFFTUBE_COOKIES,
    /// затем cookies.txt в каталоге запуска или в одном из родительских каталогов (включая каталог тестового проекта).
    /// </summary>
    public static string? FindDefaultCookies()
    {
        var fromEnv = Environment.GetEnvironmentVariable("OFFTUBE_COOKIES");
        if (!string.IsNullOrWhiteSpace(fromEnv) && File.Exists(fromEnv))
            return Path.GetFullPath(fromEnv);

        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null)
        {
            var candidate = Path.Combine(dir.FullName, "cookies.txt");
            if (File.Exists(candidate))
                return candidate;
            dir = dir.Parent;
        }

        return null;
    }

    private static string? FindOnPath(string fileName)
    {
        var pathEnv = Environment.GetEnvironmentVariable("PATH") ?? string.Empty;
        foreach (var dir in pathEnv.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            try
            {
                var full = Path.Combine(dir.Trim(), fileName);
                if (File.Exists(full)) return full;
            }
            catch (ArgumentException) { /* некорректный элемент PATH */ }
        }
        return null;
    }

    /// <summary>
    /// Скачивает лучшую аудиодорожку и конвертирует её в указанный формат (по умолчанию mp3).
    /// </summary>
    /// <param name="cookies">Путь к cookies.txt или имя браузера (chrome, firefox, edge...).</param>
    /// <returns>Путь к скачанному файлу.</returns>
    public async Task<string> DownloadAudioAsync(
        string url,
        string outputDirectory,
        string audioFormat = "mp3",
        string? audioQuality = "0",
        string? cookies = null,
        Action<string>? onOutput = null,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(url))
            throw new ArgumentException("Ссылка на видео не указана", nameof(url));

        Directory.CreateDirectory(outputDirectory);
        var fullOutputDirectory = Path.GetFullPath(outputDirectory);
        var startedAt = DateTime.Now;

        var startInfo = new ProcessStartInfo
        {
            FileName = _ytDlpPath,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8
        };

        // ArgumentList корректно экранирует спецсимволы в URL и путях
        startInfo.ArgumentList.Add("-x");                              // извлечь только аудио
        startInfo.ArgumentList.Add("--audio-format");
        startInfo.ArgumentList.Add(audioFormat);
        if (!string.IsNullOrWhiteSpace(audioQuality))
        {
            startInfo.ArgumentList.Add("--audio-quality");
            startInfo.ArgumentList.Add(audioQuality);
        }
        startInfo.ArgumentList.Add("-f");
        startInfo.ArgumentList.Add("bestaudio/best");
        startInfo.ArgumentList.Add("--no-playlist");

        // JS-рантайм (node) нужен современному yt-dlp для корректного извлечения YouTube
        if (FindOnPath("node.exe") != null)
        {
            startInfo.ArgumentList.Add("--js-runtimes");
            startInfo.ArgumentList.Add("node");
        }

        // Если cookies не переданы явно — берём cookies.txt по умолчанию (если он есть)
        if (string.IsNullOrWhiteSpace(cookies))
            cookies = FindDefaultCookies();

        if (!string.IsNullOrWhiteSpace(cookies))
        {
            if (File.Exists(cookies))
            {
                // Путь к cookies.txt (формат Netscape), например экспортированный из браузера
                startInfo.ArgumentList.Add("--cookies");
                startInfo.ArgumentList.Add(cookies);
            }
            else
            {
                // Имя браузера: "chrome", "firefox", "edge" и т.п.
                startInfo.ArgumentList.Add("--cookies-from-browser");
                startInfo.ArgumentList.Add(cookies);
            }
        }

        startInfo.ArgumentList.Add("--newline");
        startInfo.ArgumentList.Add("--no-warnings");
        startInfo.ArgumentList.Add("--encoding");
        startInfo.ArgumentList.Add("utf-8");
        startInfo.ArgumentList.Add("-o");
        startInfo.ArgumentList.Add(Path.Combine(fullOutputDirectory, "%(title)s.%(ext)s"));
        startInfo.ArgumentList.Add(url);

        var errorBuilder = new StringBuilder();

        using var process = new Process { StartInfo = startInfo };

        process.OutputDataReceived += (_, e) =>
        {
            if (string.IsNullOrEmpty(e.Data)) return;
            onOutput?.Invoke(e.Data);
        };

        process.ErrorDataReceived += (_, e) =>
        {
            if (string.IsNullOrEmpty(e.Data)) return;
            errorBuilder.AppendLine(e.Data);
            onOutput?.Invoke(e.Data);
        };

        process.Start();
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();

        try
        {
            await process.WaitForExitAsync(cancellationToken);
        }
        catch (OperationCanceledException)
        {
            try { process.Kill(entireProcessTree: true); } catch { /* процесс уже завершён */ }
            throw;
        }

        if (process.ExitCode != 0)
        {
            throw new InvalidOperationException(
                $"yt-dlp завершился с кодом {process.ExitCode}.{Environment.NewLine}{errorBuilder}");
        }

        // Ищем итоговый файл: созданный после старта загрузки, без временных расширений
        var result = Directory.GetFiles(fullOutputDirectory)
            .Where(f => !f.EndsWith(".part", StringComparison.OrdinalIgnoreCase)
                     && !f.EndsWith(".ytdl", StringComparison.OrdinalIgnoreCase))
            .Select(f => new FileInfo(f))
            .Where(f => f.LastWriteTime >= startedAt.AddSeconds(-2))
            .OrderByDescending(f => f.LastWriteTime)
            .FirstOrDefault();

        if (result == null)
            throw new InvalidOperationException("Файл не найден после завершения загрузки");

        return result.FullName;
    }
}
