using DayZModUpdater.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace DayZModUpdater
{
    class Program
    {
        static async Task Main(string[] args)
        {
            Console.Title = "DayZ Mod Updater";
            Console.WriteLine("=== DayZ Mod Updater ===");
            Console.WriteLine("Автоматическое обновление модов DayZ через SteamCMD");
            Console.WriteLine();

            try
            {
                var host = CreateHostBuilder(args).Build();

                Console.WriteLine("Запуск сервиса обновления модов...");
                Console.WriteLine("Для остановки нажмите Ctrl+C");
                Console.WriteLine();

                await host.RunAsync();
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Критическая ошибка: {ex.Message}");
                Console.WriteLine("Нажмите любую клавишу для выхода...");
                Console.ReadKey();
            }
        }

        static IHostBuilder CreateHostBuilder(string[] args) =>
            Host.CreateDefaultBuilder(args)
                .ConfigureServices((hostContext, services) =>
                {
                    services.AddLogging(builder =>
                    {
                        builder.AddConsole();
                        builder.SetMinimumLevel(LogLevel.Information);
                    });

                    services.AddSingleton<ConfigService>();

                    services.AddSingleton<SteamCmdService>(provider =>
                    {
                        var logger = provider.GetRequiredService<ILogger<SteamCmdService>>();
                        var configService = provider.GetRequiredService<ConfigService>();
                        
                        var config = configService.LoadConfigAsync().GetAwaiter().GetResult();
                        var steamCmdPath = config?.SteamCmdPath ?? "steamcmd.exe";
                        
                        if (config == null)
                        {
                            throw new InvalidOperationException("Не удалось загрузить конфигурацию");
                        }

                        return new SteamCmdService(logger, steamCmdPath, config);
                    });

                    services.AddSingleton<ModManagerService>(provider =>
                    {
                        var logger = provider.GetRequiredService<ILogger<ModManagerService>>();
                        var steamCmdService = provider.GetRequiredService<SteamCmdService>();
                        var configService = provider.GetRequiredService<ConfigService>();
                        
                        var config = configService.LoadConfigAsync().GetAwaiter().GetResult();
                        if (config == null)
                        {
                            throw new InvalidOperationException("Не удалось загрузить конфигурацию");
                        }
                        
                        return new ModManagerService(logger, steamCmdService, config);
                    });

                    services.AddSingleton<HasherRunnerService>();

                    services.AddHostedService<ModUpdaterHostedService>();
                })
                .UseConsoleLifetime();
    }
}
