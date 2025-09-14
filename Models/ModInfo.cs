namespace DayZModUpdater.Models
{
    public class ModInfo
    {
        public long SteamId { get; set; }

        public string LocalPath { get; set; } = string.Empty;

        public string Name { get; set; } = string.Empty;

        public DateTime? LastUpdated { get; set; }

        public long? LastKnownSize { get; set; }
    }
}
