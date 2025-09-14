using DayZModUpdater.Models;
using Microsoft.Extensions.Logging;
using System.IO.Compression;

namespace DayZModUpdater.Services
{
    public class ModManagerService
    {
        private readonly ILogger<ModManagerService> _logger;
        private readonly SteamCmdService _steamCmdService;
        private readonly AppConfig _config;

        public ModManagerService(ILogger<ModManagerService> logger, SteamCmdService steamCmdService, AppConfig config)
        {
            _logger = logger;
            _steamCmdService = steamCmdService;
            _config = config;
        }

        public async Task<bool> CheckAndUpdateAllModsAsync()
        {
            _logger.LogInformation("Начинаем проверку {ModCount} модов", _config.Mods.Count);
            var anyUpdated = false;
            foreach (var mod in _config.Mods)
            {
                try
                {
                    var updated = await CheckAndUpdateModAsync(mod);
                    anyUpdated = anyUpdated || updated;
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Ошибка при проверке мода {ModName} (ID: {SteamId})", 
                        mod.Name, mod.SteamId);
                }
            }

            _logger.LogInformation("Проверка модов завершена");
            return anyUpdated;
        }

        public async Task<bool> CheckAndUpdateModAsync(ModInfo mod)
        {
            _logger.LogInformation("Проверяем мод {ModName} (ID: {SteamId})", mod.Name, mod.SteamId);

            var workshopInfo = await _steamCmdService.GetWorkshopItemInfoAsync(mod.SteamId);
            if (workshopInfo == null)
            {
                _logger.LogWarning("Не удалось получить информацию о моде {ModName} из Workshop", mod.Name);
                return false;
            }

            var needsUpdate = await CheckIfModNeedsUpdate(mod, workshopInfo);
            if (!needsUpdate)
            {
                _logger.LogInformation("Мод {ModName} актуален", mod.Name);
                return false;
            }

            _logger.LogInformation("Мод {ModName} требует обновления", mod.Name);

            if (_config.CreateBackups && Directory.Exists(mod.LocalPath))
            {
                await CreateBackupAsync(mod);
            }

            // Скачиваем и устанавливаем обновление
            var success = await _steamCmdService.DownloadModAsync(mod.SteamId, mod.LocalPath);
            if (success)
            {
                // Обновляем информацию о моде
                mod.LastUpdated = workshopInfo.LastUpdated;
                mod.LastKnownSize = workshopInfo.Size;
                
                _logger.LogInformation("Мод {ModName} успешно обновлен", mod.Name);
                return true;
            }
            else
            {
                _logger.LogError("Не удалось обновить мод {ModName}", mod.Name);
                return false;
            }
        }

        private async Task<bool> CheckIfModNeedsUpdate(ModInfo mod, WorkshopItemInfo workshopInfo)
        {
            if (!Directory.Exists(mod.LocalPath))
            {
                _logger.LogInformation("Папка мода {ModName} не существует, скачиваем", mod.Name);
                return true;
            }

            return false;
        }

        private async Task CreateBackupAsync(ModInfo mod)
        {
            try
            {
                var backupDir = Path.Combine(_config.BackupDirectory, $"{mod.Name}_{mod.SteamId}");
                Directory.CreateDirectory(backupDir);

                var timestamp = DateTime.Now.ToString("yyyyMMdd_HHmmss");
                var backupFile = Path.Combine(backupDir, $"backup_{timestamp}.zip");

                _logger.LogInformation("Создаем резервную копию мода {ModName} в {BackupFile}", mod.Name, backupFile);

                using var archive = ZipFile.Open(backupFile, ZipArchiveMode.Create);
                await AddDirectoryToArchive(archive, mod.LocalPath, "");

                await CleanupOldBackups(backupDir);

                _logger.LogInformation("Резервная копия мода {ModName} создана", mod.Name);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Ошибка при создании резервной копии мода {ModName}", mod.Name);
            }
        }

        private Task AddDirectoryToArchive(ZipArchive archive, string directoryPath, string entryPrefix)
        {
            foreach (var file in Directory.GetFiles(directoryPath))
            {
                var fileName = Path.GetFileName(file);
                var entryName = string.IsNullOrEmpty(entryPrefix) ? fileName : $"{entryPrefix}/{fileName}";
                archive.CreateEntryFromFile(file, entryName);
            }

            foreach (var subDir in Directory.GetDirectories(directoryPath))
            {
                var dirName = Path.GetFileName(subDir);
                var newPrefix = string.IsNullOrEmpty(entryPrefix) ? dirName : $"{entryPrefix}/{dirName}";
                AddDirectoryToArchive(archive, subDir, newPrefix);
            }

            return Task.CompletedTask;
        }

        private async Task CleanupOldBackups(string backupDir)
        {
            try
            {
                var backupFiles = Directory.GetFiles(backupDir, "backup_*.zip")
                    .Select(f => new FileInfo(f))
                    .OrderByDescending(f => f.CreationTime)
                    .ToList();

                var filesToDelete = backupFiles.Skip(_config.MaxBackupsToKeep);
                foreach (var file in filesToDelete)
                {
                    _logger.LogInformation("Удаляем старую резервную копию {BackupFile}", file.FullName);
                    file.Delete();
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Ошибка при очистке старых резервных копий");
            }
        }
    }
}
