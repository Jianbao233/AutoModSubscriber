using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Modding;
using MegaCrit.Sts2.Core.Saves;
using MegaCrit.Sts2.Core.Saves.Managers;

namespace AutoModSubscriber.Disable;

/// <summary>Commit only after the game settings store confirms the requested switches.</summary>
public static class ModDisableApplier
{
    public sealed record DisableResult(List<string> Succeeded, List<string> Failed, bool PersistenceUncertain = false)
    {
        public bool BackupFailed { get; init; }
    }

    internal static ModSettings Settings => SaveManager.Instance.SettingsSave.ModSettings
        ?? throw new InvalidOperationException("Mod settings unavailable");

    internal static SettingsSaveManager Manager => AccessTools.Field(typeof(SaveManager), "_settingsSaveManager")
        ?.GetValue(SaveManager.Instance) as SettingsSaveManager
        ?? throw new InvalidOperationException("Settings save manager unavailable");

    internal static ISaveStore Store => AccessTools.Field(typeof(SettingsSaveManager), "_saveStore")
        ?.GetValue(Manager) as ISaveStore
        ?? throw new InvalidOperationException("Settings store unavailable");

    internal sealed record Switch(string Id, ModSource Source, bool Enabled);

    public static DisableResult Apply(IEnumerable<string> manifestIds)
    {
        var changes = new List<Switch>();
        var failed = new List<string>();
        foreach (var id in manifestIds.Distinct(StringComparer.Ordinal))
        {
            var sources = ModManager.Mods.Where(m => m.manifest?.id == id).Select(m => m.modSource).Distinct().ToList();
            if (string.IsNullOrWhiteSpace(id) || id == ModuleInit.ModId || sources.Count == 0)
                failed.Add(id);
            else
                changes.AddRange(sources.Select(source => new Switch(id, source, false)));
        }
        var result = ApplyChanges(changes);
        result.Failed.AddRange(failed);
        return result;
    }

    internal static DisableResult ApplyChanges(IReadOnlyList<Switch> changes, bool restoring = false)
    {
        var ids = changes.Select(m => m.Id).Distinct(StringComparer.Ordinal).ToList();
        if (ids.Count == 0) return new([], []);
        if (!restoring && !ModBackup.Ensure()) return new([], ids) { BackupFailed = true };

        ISaveStore? store = null;
        string? originalFile = null;
        bool saveAttempted = false;
        bool persistenceUncertain = false;
        ModSettings? settings = null;
        List<SettingsSaveMod>? originalRows = null;
        try
        {
            var manager = Manager;
            store = Store;
            originalFile = store.ReadFile("settings.save");
            if (originalFile == null && store.FileExists("settings.save"))
                throw new InvalidOperationException("Cannot read the existing settings file");
            settings = Settings;
            originalRows = settings.ModList;
            settings.ModList = originalRows.Select(m => new SettingsSaveMod
                { Id = m.Id, Source = m.Source, IsEnabled = m.IsEnabled }).ToList();
            foreach (var change in changes)
            {
                var matches = settings.ModList.Where(m => m.Id == change.Id && m.Source == change.Source).ToList();
                if (matches.Count == 0)
                    settings.ModList.Add(new SettingsSaveMod { Id = change.Id, Source = change.Source, IsEnabled = change.Enabled });
                foreach (var row in matches) row.IsEnabled = change.Enabled;
            }

            // SaveManager.SaveSettings swallows I/O failures. Verify all saved rows, including duplicates.
            saveAttempted = true;
            manager.SaveSettings();
            using var saved = JsonDocument.Parse(store.ReadFile("settings.save")
                ?? throw new InvalidOperationException("Saved settings could not be read back"));
            var rows = saved.RootElement.GetProperty("mod_settings").GetProperty("mod_list").EnumerateArray()
                .Select(row => new Switch(row.GetProperty("id").GetString()!, ReadSource(row.GetProperty("source")),
                    row.GetProperty("is_enabled").GetBoolean())).ToList();
            if (!rows.SequenceEqual(settings.ModList.Select(m => new Switch(m.Id, m.Source, m.IsEnabled))))
                throw new InvalidOperationException("Persisted mod switches differ from requested settings");
            GD.Print($"{ModuleInit.LogTag} SaveSettings verified: {ids.Count} mod(s), restore={restoring}");
            return new(ids, []);
        }
        catch (Exception ex)
        {
            GD.PrintErr($"{ModuleInit.LogTag} SaveSettings failed: {ex}");
            if (settings != null && originalRows != null) settings.ModList = originalRows;
            if (saveAttempted && store != null)
            {
                try
                {
                    // A write can succeed before read-back fails. Restore the exact original
                    // file through the native store, including the original absence of a file.
                    if (originalFile != null) store.WriteFile("settings.save", originalFile);
                    else if (store.FileExists("settings.save")) store.DeleteFile("settings.save");
                    if (store.ReadFile("settings.save") != originalFile)
                        throw new InvalidOperationException("Settings rollback could not be verified");
                    GD.Print($"{ModuleInit.LogTag} Settings rollback verified");
                }
                catch (Exception rollbackError)
                {
                    persistenceUncertain = true;
                    GD.PrintErr($"{ModuleInit.LogTag} Settings rollback failed; persisted state is uncertain: {rollbackError}");
                }
            }
        }

        return new DisableResult([], ids, persistenceUncertain);
    }

    private static ModSource ReadSource(JsonElement value)
    {
        if (value.ValueKind == JsonValueKind.Number) return (ModSource)value.GetInt32();
        string? name = value.GetString();
        if (Enum.TryParse<ModSource>(name, ignoreCase: true, out var parsed)) return parsed;
        // Native settings serialize enum values with snake_case (mods_directory,
        // steam_workshop), rather than their C# names.
        foreach (var source in Enum.GetValues<ModSource>())
            if (JsonNamingPolicy.SnakeCaseLower.ConvertName(source.ToString()) == name) return source;
        throw new InvalidOperationException($"Unknown saved mod source: {name}");
    }
}
