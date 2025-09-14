using DayZModUpdater.Models;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;


namespace DayZModUpdater.Services
{
    public class ModUpdaterHostedService : BackgroundService
    {
        private readonly ILogger<ModUpdaterHostedService> _logger;
        private readonly ModManagerService _modManager;
        private readonly HasherRunnerService _hasherRunner;
        private readonly ConfigService _configService;
        private Timer? _timer;

        public ModUpdaterHostedService(
            ILogger<ModUpdaterHostedService> logger, 
            ModManagerService modManager,
            ConfigService configService,
            HasherRunnerService hasherRunner)
        {
            _logger = logger;
            _modManager = modManager;
            _configService = configService;
            _hasherRunner = hasherRunner;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            _logger.LogInformation("Сервис обновления модов DayZ запущен");

            var config = await _configService.LoadConfigAsync();
            if (config == null)
            {
                _logger.LogError("Не удалось загрузить конфигурацию. Сервис останавливается");
                return;
            }

            if (config.Mods.Count == 0)
            {
                _logger.LogWarning("В конфигурации не указано ни одного мода");
            }

            _logger.LogInformation("Загружена конфигурация с {ModCount} модами. Интервал проверки: {Interval} секунд", 
                config.Mods.Count, config.CheckIntervalSeconds);

            _ = Task.Run(async () =>
            {
                try
                {
                    var initialUpdated = await _modManager.CheckAndUpdateAllModsAsync();
                    await RunHasherIfNeeded(initialUpdated);
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Ошибка при первой проверке модов");
                }
            }, stoppingToken);

            var interval = TimeSpan.FromSeconds(config.CheckIntervalSeconds);
            _timer = new Timer(DoWork, null, interval, interval);

            try
            {
                await Task.Delay(Timeout.Infinite, stoppingToken);
            }
            catch (OperationCanceledException)
            {
                _logger.LogInformation("Получен сигнал остановки сервиса");
            }
        }

        private async void DoWork(object? state)
        {
            try
            {
                _logger.LogInformation("Запуск периодической проверки модов");
                var anyUpdated = await _modManager.CheckAndUpdateAllModsAsync();
                await RunHasherIfNeeded(anyUpdated);
            
                await _configService.SaveConfigAsync();
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Ошибка при периодической проверке модов");
            }
        }

        public override void Dispose()
        {
            _timer?.Dispose();
            base.Dispose();
        }

        private async Task RunHasherIfNeeded(bool anyUpdated)
        {
            try
            {
                if (!anyUpdated) return;

                var cfg = _configService.GetConfig();
                if (cfg == null) return;
                if (!cfg.EnableClientHasher) return;

                _logger.LogInformation("Изменения найдены. Запускаем хешер клиента...");
                var ok = await _hasherRunner.RunAsync(cfg.ClientHasherPath, cfg.ClientDirectoryPath);
                if (ok)
                {
                    _logger.LogInformation("Хешер успешно завершил работу");
                }
                else
                {
                    _logger.LogWarning("Хешер завершился с ошибкой");
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Ошибка при запуске хешера клиента");
            }
        }
    }
}
