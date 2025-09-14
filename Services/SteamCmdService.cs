using DayZModUpdater.Models;
using Microsoft.Extensions.Logging;
using System.Diagnostics;
using System.Text.Json;

namespace DayZModUpdater.Services
{
    public class SteamCmdService
    {
        private readonly ILogger<SteamCmdService> _logger;
        private readonly string _steamCmdPath;
        private readonly AppConfig _config;

        public SteamCmdService(ILogger<SteamCmdService> logger, string steamCmdPath, AppConfig config)
        {
            _logger = logger;
            _steamCmdPath = steamCmdPath;
            _config = config;
        }


        public async Task<WorkshopItemInfo?> GetWorkshopItemInfoAsync(long steamId)
        {
            try
            {
                var args = BuildWorkshopDownloadArgs(steamId);
                var result = await ExecuteSteamCmdAsync(args);
                
                if (result.Success)
                {
                    return await ParseWorkshopItemInfo(steamId);
                }
                
                _logger.LogError("Не удалось получить информацию о моде {SteamId}: {Error}", steamId, result.Error);
                return null;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Ошибка при получении информации о моде {SteamId}", steamId);
                return null;
            }
        }


        public async Task<bool> DownloadModAsync(long steamId, string targetPath)
        {
            try
            {
                _logger.LogInformation("Скачивание мода {SteamId} в {TargetPath}", steamId, targetPath);
                
                var attempts = Math.Max(1, _config.DownloadRetryCount + 1);
                (bool Success, string Output, string Error) result = (false, string.Empty, string.Empty);
                for (var i = 1; i <= attempts; i++)
                {
                    var args = BuildWorkshopDownloadArgs(steamId);
                    _logger.LogInformation("SteamCMD попытка {Attempt}/{Total}: {Args}", i, attempts, args);
                    result = await ExecuteSteamCmdAsync(args);
                    if (result.Success)
                    {
                        break;
                    }
                    await Task.Delay(TimeSpan.FromSeconds(3));
                }
                
                if (!result.Success)
                {
                    _logger.LogError("Не удалось скачать мод {SteamId}: {Error}", steamId, result.Error);
                    return false;
                }

                var downloadedPath = await FindDownloadedMod(steamId);
                if (downloadedPath == null)
                {
                    _logger.LogError("Скачанный мод {SteamId} не найден", steamId);
                    return false;
                }

                await CopyModToTargetPath(downloadedPath, targetPath);
                
                _logger.LogInformation("Мод {SteamId} успешно скачан и скопирован", steamId);
                return true;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Ошибка при скачивании мода {SteamId}", steamId);
                return false;
            }
        }

        private string BuildWorkshopDownloadArgs(long steamId)
        {
            var loginPart = _config.UseAnonymousLogin
                ? "+login anonymous"
                : $"+login {_config.SteamUsername} {_config.SteamPassword}";

            var validatePart = _config.ValidateDownloads ? " validate" : string.Empty;
            var appId = _config.AppId;
            return $"{loginPart} +workshop_download_item {appId} {steamId}{validatePart} +quit";
        }

        private async Task<(bool Success, string Output, string Error)> ExecuteSteamCmdAsync(string arguments)
        {
            try
            {
                var processInfo = new ProcessStartInfo
                {
                    FileName = _steamCmdPath,
                    Arguments = arguments,
                    UseShellExecute = false,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    CreateNoWindow = true
                };

                try
                {
                    var enc = _config.SteamCmdEncoding?.ToLowerInvariant();
                    if (!string.IsNullOrWhiteSpace(enc))
                    {
                        switch (enc)
                        {
                            case "utf8":
                            case "utf-8":
                                Console.OutputEncoding = System.Text.Encoding.UTF8;
                                Console.InputEncoding = System.Text.Encoding.UTF8;
                                break;
                            case "cp1251":
                                Console.OutputEncoding = System.Text.Encoding.GetEncoding(1251);
                                Console.InputEncoding = System.Text.Encoding.GetEncoding(1251);
                                break;
                            case "cp866":
                                Console.OutputEncoding = System.Text.Encoding.GetEncoding(866);
                                Console.InputEncoding = System.Text.Encoding.GetEncoding(866);
                                break;
                            case "oem":
                            default:
                                Console.OutputEncoding = System.Text.Encoding.GetEncoding(System.Globalization.CultureInfo.CurrentCulture.TextInfo.OEMCodePage);
                                Console.InputEncoding = System.Text.Encoding.GetEncoding(System.Globalization.CultureInfo.CurrentCulture.TextInfo.OEMCodePage);
                                break;
                        }
                    }
                }
                catch { }

                using var process = new Process { StartInfo = processInfo, EnableRaisingEvents = true };
                var stdoutBuilder = new System.Text.StringBuilder();
                var stderrBuilder = new System.Text.StringBuilder();

                process.OutputDataReceived += (_, e) =>
                {
                    if (e.Data == null) return;
                    stdoutBuilder.AppendLine(e.Data);
                    if (_config.LogSteamCmdOutput)
                    {
                        _logger.LogInformation("[SteamCMD][OUT] {Line}", e.Data);
                    }
                };
                process.ErrorDataReceived += (_, e) =>
                {
                    if (e.Data == null) return;
                    stderrBuilder.AppendLine(e.Data);
                    if (_config.LogSteamCmdOutput)
                    {
                        _logger.LogWarning("[SteamCMD][ERR] {Line}", e.Data);
                    }
                };

                if (!process.Start())
                {
                    return (false, "", "Не удалось запустить SteamCMD");
                }

                process.BeginOutputReadLine();
                process.BeginErrorReadLine();

                await process.WaitForExitAsync();

                var output = stdoutBuilder.ToString();
                var error = stderrBuilder.ToString();

                if (_config.LogSteamCmdOutput)
                {
                    try
                    {
                        Directory.CreateDirectory(_config.SteamCmdLogDirectory);
                        var logFile = Path.Combine(_config.SteamCmdLogDirectory, $"steamcmd_{DateTime.Now:yyyyMMdd_HHmmss}.log");
                        await File.WriteAllTextAsync(logFile, $"ARGS: {arguments}\n\n=== STDOUT ===\n{output}\n\n=== STDERR ===\n{error}");
                        _logger.LogInformation("Лог SteamCMD сохранен: {Path}", logFile);
                    }
                    catch (Exception ex)
                    {
                        _logger.LogWarning(ex, "Не удалось сохранить лог SteamCMD в файл");
                    }
                }

                var success = process.ExitCode == 0;
                return (success, output, error);
            }
            catch (Exception ex)
            {
                return (false, "", ex.Message);
            }
        }

        private Task<string?> FindDownloadedMod(long steamId)
        {
            var steamCmdDir = Path.GetDirectoryName(_steamCmdPath) ?? "";
            var workshopPath = Path.Combine(steamCmdDir, "steamapps", "workshop", "content", "221100", steamId.ToString());
            
            if (Directory.Exists(workshopPath))
            {
                return Task.FromResult<string?>(workshopPath);
            }

            var alternativePaths = new[]
            {
                Path.Combine(Environment.CurrentDirectory, "steamapps", "workshop", "content", "221100", steamId.ToString()),
                Path.Combine(@"C:\steamcmd", "steamapps", "workshop", "content", "221100", steamId.ToString())
            };

            foreach (var path in alternativePaths)
            {
                if (Directory.Exists(path))
                {
                    return Task.FromResult<string?>(path);
                }
            }

            return Task.FromResult<string?>(null);
        }


        private async Task CopyModToTargetPath(string sourcePath, string targetPath)
        {
            if (Directory.Exists(targetPath))
            {
                Directory.Delete(targetPath, true);
            }

            Directory.CreateDirectory(targetPath);
            await CopyDirectoryRecursively(sourcePath, targetPath);
        }


        private async Task CopyDirectoryRecursively(string sourceDir, string targetDir)
        {
            foreach (var file in Directory.GetFiles(sourceDir))
            {
                var fileName = Path.GetFileName(file);
                var targetFile = Path.Combine(targetDir, fileName);
                File.Copy(file, targetFile, true);
            }

            foreach (var subDir in Directory.GetDirectories(sourceDir))
            {
                var dirName = Path.GetFileName(subDir);
                var targetSubDir = Path.Combine(targetDir, dirName);
                Directory.CreateDirectory(targetSubDir);
                await CopyDirectoryRecursively(subDir, targetSubDir);
            }
        }

        private async Task<WorkshopItemInfo?> ParseWorkshopItemInfo(long steamId)
        {
            var downloadedPath = await FindDownloadedMod(steamId);
            if (downloadedPath == null) return null;

            var dirInfo = new DirectoryInfo(downloadedPath);
            var totalSize = dirInfo.EnumerateFiles("*", SearchOption.AllDirectories).Sum(f => f.Length);
            var lastModified = dirInfo.EnumerateFiles("*", SearchOption.AllDirectories)
                                     .Max(f => f.LastWriteTime);

            return new WorkshopItemInfo
            {
                SteamId = steamId,
                Size = totalSize,
                LastUpdated = lastModified
            };
        }
    }

    public class WorkshopItemInfo
    {
        public long SteamId { get; set; }
        public long Size { get; set; }
        public DateTime LastUpdated { get; set; }
    }
}
