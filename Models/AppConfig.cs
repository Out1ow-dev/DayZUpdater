namespace DayZModUpdater.Models
{
    public class AppConfig
    {
        public int CheckIntervalSeconds { get; set; } = 300; 

        public string SteamCmdPath { get; set; } = "steamcmd.exe";

        public List<ModInfo> Mods { get; set; } = new List<ModInfo>();

        public bool VerboseLogging { get; set; } = true;

        public bool CreateBackups { get; set; } = true;

        public string BackupDirectory { get; set; } = "backups";

        public int MaxBackupsToKeep { get; set; } = 3;

        public bool LogSteamCmdOutput { get; set; } = true;

        public string SteamCmdLogDirectory { get; set; } = "steamcmd-logs";
        public bool UseAnonymousLogin { get; set; } = true;
        public string? SteamUsername { get; set; }

        public string? SteamPassword { get; set; }

        public string? SteamGuardCode { get; set; }

        public int AppId { get; set; } = 221100;

        public bool ValidateDownloads { get; set; } = true;

        public int DownloadRetryCount { get; set; } = 2;

        public string SteamCmdEncoding { get; set; } = "oem";

        public bool EnableClientHasher { get; set; } = false;

        public string ClientHasherPath { get; set; } = @"C:\\Users\\User\\Downloads\\RGDayZ.Hashes.exe";

        public string ClientDirectoryPath { get; set; } = @"F:\\Games\\DayZ\\Content";

        public bool ClientHasherAutoType { get; set; } = true;

        public int ClientHasherSendKeysDelayMs { get; set; } = 1200;

        public bool ClientHasherUsePowershell { get; set; } = true;

        public bool ClientHasherCopyOutput { get; set; } = false;
        public string ClientHasherCopyTargetPath { get; set; } = @"C:\\DayZServer\\download_info.json";

        public bool ClientHasherCopyOverwrite { get; set; } = true;

        public string ClientHasherOutputFileName { get; set; } = "download_info.json";

        public bool ClientHasherAutoClose { get; set; } = true;

        public int ClientHasherMaxWaitSeconds { get; set; } = 600;
    }
}
