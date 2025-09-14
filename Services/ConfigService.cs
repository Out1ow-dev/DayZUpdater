    using DayZModUpdater.Models;
    using Microsoft.Extensions.Logging;
    using Newtonsoft.Json;
    
    public class ConfigService
    {
        private readonly ILogger<ConfigService> _logger;
        private readonly string _configPath;
        private AppConfig? _config;

        public ConfigService(ILogger<ConfigService> logger, string configPath = "config.json")
        {
            _logger = logger;
            _configPath = configPath;
        }

        public async Task<AppConfig?> LoadConfigAsync()
        {
            try
            {
                if (!File.Exists(_configPath))
                {
                    _logger.LogWarning("Файл конфигурации {ConfigPath} не найден. Создаем пример конфигурации", _configPath);
                    await CreateDefaultConfigAsync();
                    return null;
                }

                var json = await File.ReadAllTextAsync(_configPath);
                _config = JsonConvert.DeserializeObject<AppConfig>(json);
                
                if (_config == null)
                {
                    _logger.LogError("Не удалось десериализовать конфигурацию");
                    return null;
                }

                _logger.LogInformation("Конфигурация успешно загружена из {ConfigPath}", _configPath);
                return _config;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Ошибка при загрузке конфигурации из {ConfigPath}", _configPath);
                return null;
            }
        }

        public async Task SaveConfigAsync()
        {
            if (_config == null) return;

            try
            {
                var json = JsonConvert.SerializeObject(_config, Formatting.Indented);
                await File.WriteAllTextAsync(_configPath, json);
                _logger.LogDebug("Конфигурация сохранена в {ConfigPath}", _configPath);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Ошибка при сохранении конфигурации в {ConfigPath}", _configPath);
            }
        }

        private async Task CreateDefaultConfigAsync()
        {
            var defaultConfig = new AppConfig
            {
                CheckIntervalSeconds = 300,
                SteamCmdPath = "steamcmd.exe",
                VerboseLogging = true,
                CreateBackups = true,
                BackupDirectory = "backups",
                MaxBackupsToKeep = 3,
                LogSteamCmdOutput = true,
                SteamCmdLogDirectory = "steamcmd-logs",
                UseAnonymousLogin = true,
                AppId = 221100,
                ValidateDownloads = true,
                DownloadRetryCount = 2,
                SteamCmdEncoding = "oem",
                Mods = new List<ModInfo>
                {
                    new ModInfo
                    {
                        SteamId = 1559212036, 
                        LocalPath = @"C:\DayZServer\@CF",
                        Name = "Community Framework"
                    },
                    new ModInfo
                    {
                        SteamId = 1565871491, 
                        LocalPath = @"C:\DayZServer\@AnotherMod",
                        Name = "Example Mod"
                    }
                }
            };

            try
            {
                var json = JsonConvert.SerializeObject(defaultConfig, Formatting.Indented);
                await File.WriteAllTextAsync(_configPath, json);
                _logger.LogInformation("Создан пример конфигурационного файла {ConfigPath}. Отредактируйте его и запустите программу снова", _configPath);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Ошибка при создании конфигурационного файла {ConfigPath}", _configPath);
            }
        }

        public AppConfig? GetConfig() => _config;
    }