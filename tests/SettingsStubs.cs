using System.Reflection;
using System.Text.Json;
using MegaCrit.Sts2.Core.Modding;
using MegaCrit.Sts2.Core.Saves;
using MegaCrit.Sts2.Core.Saves.Managers;

// A controllable in-memory game store. The legacy backup path exercises the same
// serialization and settings transaction without requiring a game assembly.
namespace MegaCrit.Sts2.Core.Modding
{
    public enum ModSource { None, ModsDirectory, SteamWorkshop }
    public enum ModLoadState { None, Loaded, Failed, Disabled, DisabledDuplicate, AddedAtRuntime }
    public record Manifest(string id, string version);
    public record Mod(Manifest manifest, ModSource modSource, ModLoadState state, ulong? workshopId = null, string path = "");
    public static class ModManager { public static List<Mod> Mods { get; } = []; }
    public class SettingsSaveMod
    {
        public string Id { get; set; } = "";
        public ModSource Source { get; set; }
        public bool IsEnabled { get; set; }
    }
    public class ModSettings
    {
        public List<SettingsSaveMod> ModList { get; set; } = [];
        public bool IsModDisabled(Mod mod) => IsModDisabled(mod.manifest.id, mod.modSource);
        public bool IsModDisabled(string id, ModSource source) =>
            ModList.Any(s => s.Id == id && s.Source == source && !s.IsEnabled);
    }
}

namespace MegaCrit.Sts2.Core.Saves
{
    public sealed class ISaveStore
    {
        public Dictionary<string, string> Files { get; } = [];
        public bool ReadOnly;
        public bool FileExists(string file) => Files.ContainsKey(file);
        public string? ReadFile(string file) => Files.GetValueOrDefault(file);
        public void WriteFile(string file, string data)
        {
            if (ReadOnly) throw new IOException("read only");
            Files[file] = data;
        }
        public void DeleteFile(string file) => Files.Remove(file);
    }
    public class SaveManager
    {
        public readonly SettingsSaveManager _settingsSaveManager = new();
        public static SaveManager Instance { get; set; } = new();
        public SaveManager SettingsSave => this;
        public ModSettings ModSettings { get; } = new();
    }
}

namespace MegaCrit.Sts2.Core.Saves.Managers
{
    public class SettingsSaveManager
    {
        public readonly ISaveStore _saveStore = new();
        public bool CorruptNextSave;
        public void SaveSettings()
        {
            var rows = SaveManager.Instance.ModSettings.ModList.Select(m =>
                new { id = m.Id, source = JsonNamingPolicy.SnakeCaseLower.ConvertName(m.Source.ToString()), is_enabled = m.IsEnabled });
            var json = JsonSerializer.Serialize(new { mod_settings = new { mod_list = rows } });
            _saveStore.WriteFile("settings.save", CorruptNextSave ? "{}" : json);
            CorruptNextSave = false;
        }
    }
}

namespace HarmonyLib
{
    public static class AccessTools { public static FieldInfo? Field(Type type, string field) => type.GetField(field); }
}
namespace AutoModSubscriber.Compat
{
    internal static class GameApi { internal static ulong? WorkshopId(Mod mod) => mod.workshopId; }
}
namespace AutoModSubscriber.Protocol
{
    internal static class HostInitialInfoSidecarPatch { internal static ulong ExtractFileIdFromPath(string path) => 0; }
}
