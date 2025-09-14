using Microsoft.Extensions.Logging;
using System.Diagnostics;
using DayZModUpdater.Models;

namespace DayZModUpdater.Services
{
    public class HasherRunnerService
    {
        private readonly ILogger<HasherRunnerService> _logger;
        private readonly ConfigService _configService;

        public HasherRunnerService(ILogger<HasherRunnerService> logger, ConfigService configService)
        {
            _logger = logger;
            _configService = configService;
        }

        public async Task<bool> RunAsync(string hasherExePath, string clientDirectoryPath)
        {
            try
            {
                var cfg = _configService.GetConfig();
                if (string.IsNullOrWhiteSpace(hasherExePath) || !File.Exists(hasherExePath))
                {
                    _logger.LogWarning("Хешер не найден: {Path}", hasherExePath);
                    return false;
                }
                if (string.IsNullOrWhiteSpace(clientDirectoryPath) || !Directory.Exists(clientDirectoryPath))
                {
                    _logger.LogWarning("Папка клиента не найдена: {Path}", clientDirectoryPath);
                    return false;
                }

                _logger.LogInformation("Запуск хешера: {Exe}", hasherExePath);

                if (cfg?.ClientHasherAutoType == true && cfg.ClientHasherUsePowershell)
                {
                    var hasherProcInfo = new ProcessStartInfo
                    {
                        FileName = hasherExePath,
                        UseShellExecute = true,
                        CreateNoWindow = false,
                        WorkingDirectory = Path.GetDirectoryName(hasherExePath) ?? Environment.CurrentDirectory,
                        WindowStyle = ProcessWindowStyle.Normal
                    };

                    using var hasherProc = Process.Start(hasherProcInfo);
                    if (hasherProc == null)
                    {
                        _logger.LogError("Не удалось запустить хешер");
                        return false;
                    }

                    var delayMs = Math.Max(200, cfg.ClientHasherSendKeysDelayMs);
                    await Task.Delay(delayMs);

                    var escapedPath = clientDirectoryPath.Replace("'", "''");
                    var psScript = $"$ws = New-Object -ComObject WScript.Shell; " +
                                   $"$pid = {hasherProc.Id}; $path = '{escapedPath}'; " +
                                   $"Start-Sleep -Milliseconds {Math.Min(5000, delayMs)}; " +
                                   $"$ws.AppActivate($pid) | Out-Null; Start-Sleep -Milliseconds 200; " +
                                   $"$ws.SendKeys($path); $ws.SendKeys('~'); " +
                                   $"Wait-Process -Id $pid; exit (Get-Process -Id $pid).ExitCode;";

                    var psInfo = new ProcessStartInfo
                    {
                        FileName = "powershell.exe",
                        Arguments = $"-NoProfile -ExecutionPolicy Bypass -Command \"{psScript}\"",
                        UseShellExecute = false,
                        RedirectStandardOutput = true,
                        RedirectStandardError = true,
                        CreateNoWindow = true
                    };

                    using var ps = new Process { StartInfo = psInfo };
                    ps.Start();
                    var psOut = await ps.StandardOutput.ReadToEndAsync();
                    var psErr = await ps.StandardError.ReadToEndAsync();
                    await ps.WaitForExitAsync();

                    _logger.LogDebug("[Hasher][PS OUT] {Out}", psOut);
                    if (!string.IsNullOrWhiteSpace(psErr))
                        _logger.LogDebug("[Hasher][PS ERR] {Err}", psErr);

                    var success = await WaitForHasherOutputAsync(clientDirectoryPath, cfg.ClientHasherOutputFileName, TimeSpan.FromSeconds(Math.Max(10, cfg.ClientHasherMaxWaitSeconds)));

                    if (cfg.ClientHasherAutoClose)
                    {
                        try { if (!hasherProc.HasExited) hasherProc.CloseMainWindow(); } catch { }
                        // даём время закрыться мягко
                        await Task.Delay(1000);
                        try { if (!hasherProc.HasExited) hasherProc.Kill(true); } catch { }
                    }

                    if (success)
                    {
                        await TryCopyHasherOutputAsync(clientDirectoryPath);
                        _logger.LogInformation("Hasher completed and output detected.");
                        await RunRcloneAfterHasherAsync();
                    }

                    try { if (!hasherProc.HasExited) await hasherProc.WaitForExitAsync(); } catch { }
                    _logger.LogInformation("Hasher exit code: {Code}", hasherProc.HasExited ? hasherProc.ExitCode : -1);
                    return success;
                }

                var processInfo = new ProcessStartInfo
                {
                    FileName = hasherExePath,
                    UseShellExecute = false,
                    RedirectStandardInput = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    CreateNoWindow = false,
                    WorkingDirectory = Path.GetDirectoryName(hasherExePath) ?? Environment.CurrentDirectory
                };

                using var process = new Process { StartInfo = processInfo, EnableRaisingEvents = true };
                process.Start();
                await Task.Delay(500);
                await process.StandardInput.WriteLineAsync(clientDirectoryPath);
                process.StandardInput.Close();
                var successStdin = await WaitForHasherOutputAsync(clientDirectoryPath, _configService.GetConfig()?.ClientHasherOutputFileName ?? "download_info.json", TimeSpan.FromSeconds(Math.Max(10, _configService.GetConfig()?.ClientHasherMaxWaitSeconds ?? 600)));
                try { if (!process.HasExited) await process.WaitForExitAsync(); } catch { }
                _logger.LogInformation("Hasher exit code: {Code}", process.HasExited ? process.ExitCode : -1);
                if (successStdin)
                {
                    var output = string.Empty;
                    try { output = await process.StandardOutput.ReadToEndAsync(); } catch { }
                    await TryCopyHasherOutputAsync(clientDirectoryPath, output);
                    await RunRcloneAfterHasherAsync();
                }
                return successStdin;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Ошибка при запуске хешера");
                return false;
            }
        }

        private async Task RunRcloneAfterHasherAsync()
        {
            try
            {
                var exe = "rclone";
                var args = "sync -v -P --log-file=rclone.log D:\\RGDayZSync REG://rgdayz-new --fast-list --s3-upload-concurrency 10 --s3-chunk-size 128M";

                var psi = new ProcessStartInfo
                {
                    FileName = exe,
                    Arguments = args,
                    UseShellExecute = false,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    CreateNoWindow = true
                };

                using var proc = new Process { StartInfo = psi, EnableRaisingEvents = true };
                var stdout = new System.Text.StringBuilder();
                var stderr = new System.Text.StringBuilder();

                proc.OutputDataReceived += (_, e) =>
                {
                    if (e.Data == null) return;
                    stdout.AppendLine(e.Data);
                    _logger.LogInformation("[rclone][OUT] {Line}", e.Data);
                };
                proc.ErrorDataReceived += (_, e) =>
                {
                    if (e.Data == null) return;
                    stderr.AppendLine(e.Data);
                    _logger.LogWarning("[rclone][ERR] {Line}", e.Data);
                };

                _logger.LogInformation("Запуск rclone: {Args}", args);
                if (!proc.Start())
                {
                    _logger.LogWarning("Не удалось запустить rclone");
                    return;
                }
                proc.BeginOutputReadLine();
                proc.BeginErrorReadLine();
                await proc.WaitForExitAsync();
                _logger.LogInformation("rclone завершился с кодом: {Code}", proc.ExitCode);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Ошибка при выполнении rclone");
            }
        }

        private async Task<bool> WaitForHasherOutputAsync(string baseDirectory, string fileName, TimeSpan timeout)
        {
            try
            {
                var deadline = DateTime.UtcNow + timeout;
                var candidate = Path.Combine(baseDirectory, fileName);
                while (DateTime.UtcNow < deadline)
                {
                    if (File.Exists(candidate))
                    {
                        long size1 = new FileInfo(candidate).Length;
                        await Task.Delay(300);
                        long size2 = new FileInfo(candidate).Length;
                        if (size1 == size2)
                        {
                            return true;
                        }
                    }
                    await Task.Delay(500);
                }
                _logger.LogWarning("Таймаут ожидания файла результата хешера: {Path}", candidate);
                return false;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Ошибка ожидания файла результата хешера");
                return false;
            }
        }

        private async Task TryCopyHasherOutputAsync(string clientDirectoryPath, string? capturedStdOut = null)
        {
            try
            {
                var cfg = _configService.GetConfig();
                if (cfg == null) return;
                if (!cfg.ClientHasherCopyOutput) return;

                string? outputPath = null;
                if (!string.IsNullOrWhiteSpace(capturedStdOut))
                {
                    using var reader = new StringReader(capturedStdOut);
                    string? line;
                    while ((line = reader.ReadLine()) != null)
                    {
                        const string marker = "Output saved to:";
                        var idx = line.IndexOf(marker, StringComparison.OrdinalIgnoreCase);
                        if (idx >= 0)
                        {
                            outputPath = line.Substring(idx + marker.Length).Trim();
                            break;
                        }
                    }
                }

                if (string.IsNullOrWhiteSpace(outputPath))
                {
                    var defaultFile = Path.Combine(clientDirectoryPath, "download_info.json");
                    if (File.Exists(defaultFile))
                    {
                        outputPath = defaultFile;
                    }
                }

                if (string.IsNullOrWhiteSpace(outputPath) || !File.Exists(outputPath))
                {
                    _logger.LogWarning("Файл результата хешера не найден");
                    return;
                }

                var target = cfg.ClientHasherCopyTargetPath;
                if (string.IsNullOrWhiteSpace(target))
                {
                    _logger.LogWarning("Путь назначения для копирования результата не задан");
                    return;
                }

                string targetFilePath = target;
                try
                {
                    if (Directory.Exists(target) || target.EndsWith("\\") || target.EndsWith("/"))
                    {
                        Directory.CreateDirectory(target);
                        targetFilePath = Path.Combine(target, "download_info.json");
                    }
                    else
                    {
                        var dir = Path.GetDirectoryName(target);
                        if (!string.IsNullOrWhiteSpace(dir)) Directory.CreateDirectory(dir);
                    }
                }
                catch { }

                File.Copy(outputPath, targetFilePath, cfg.ClientHasherCopyOverwrite);
                _logger.LogInformation("Скопирован файл результата: {From} -> {To}", outputPath, targetFilePath);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Не удалось скопировать файл результата хешера");
            }
        }
    }
}


