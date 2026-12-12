using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Modding;
using MegaCrit.Sts2.Core.Saves;
using MegaCrit.Sts2.Core.Saves.Managers;

namespace AutoModSubscriber.Disable;

/// <summary>
/// 把用户勾选的"我有 host 没有"的 mod 写为禁用，并落盘 settings.save。
/// 由于 ModManager._settings 是 private static，用 AccessTools 反射读。
/// </summary>
public static class ModDisableApplier
{
    public sealed record DisableResult(List<string> Succeeded, List<string> Failed, bool PersistenceUncertain = false);

    public static DisableResult Apply(IEnumerable<string> manifestIds)
    {
        var succ = new List<string>();
        var fail = new List<string>();

        ModSettings? settings = TryGetModSettings();
        if (settings == null)
        {
            foreach (var id in manifestIds) fail.Add(id);
            GD.PrintErr($"{ModuleInit.LogTag} Apply: ModManager._settings is null");
            return new DisableResult(succ, fail);
        }

        var loadedMods = ModManager.Mods;
        var before = settings.ModList.Select(m => new SettingsSaveMod
            { Id = m.Id, Source = m.Source, IsEnabled = m.IsEnabled }).ToList();

        foreach (var id in manifestIds.Distinct(StringComparer.Ordinal))
        {
            try
            {
                var sources = loadedMods.Where(m => m.manifest?.id == id)
                    .Select(m => m.modSource).Distinct().ToList();
                if (string.IsNullOrEmpty(id) || sources.Count == 0)
                    throw new InvalidOperationException($"Unknown installed mod: {id}");
                // Disable all installed sources so a Workshop copy cannot replace a disabled local copy.
                foreach (var existing in settings.ModList.Where(m => m.Id == id)) existing.IsEnabled = false;
                foreach (var source in sources)
                {
                    if (!settings.ModList.Any(m => m.Id == id && m.Source == source))
                        settings.ModList.Add(new SettingsSaveMod { Id = id, Source = source, IsEnabled = false });
                }
                succ.Add(id);
            }
            catch (Exception ex)
            {
                GD.PrintErr($"{ModuleInit.LogTag} Apply disable for {id} failed: {ex}");
                fail.Add(id);
            }
        }

        if (succ.Count == 0) return new DisableResult(succ, fail);
        ISaveStore? store = null;
        string? originalFile = null;
        bool saveAttempted = false;
        bool persistenceUncertain = false;
        try
        {
            // SaveManager.SaveSettings swallows I/O failures. Call its native settings manager
            // and verify the persisted entries before reporting success.
            var manager = AccessTools.Field(typeof(SaveManager), "_settingsSaveManager")
                ?.GetValue(SaveManager.Instance) as SettingsSaveManager
                ?? throw new InvalidOperationException("Settings save manager is unavailable");
            store = AccessTools.Field(typeof(SettingsSaveManager), "_saveStore")
                ?.GetValue(manager) as ISaveStore
                ?? throw new InvalidOperationException("Settings save store is unavailable");
            originalFile = store.ReadFile("settings.save");
            if (originalFile == null && store.FileExists("settings.save"))
                throw new InvalidOperationException("Cannot back up the existing settings file");
            saveAttempted = true;
            manager.SaveSettings();
            using var saved = JsonDocument.Parse(store.ReadFile("settings.save")
                ?? throw new InvalidOperationException("Saved settings could not be read back"));
            var rows = saved.RootElement.GetProperty("mod_settings").GetProperty("mod_list");
            foreach (var expected in settings.ModList.Where(m => succ.Contains(m.Id)))
            {
                bool verified = rows.EnumerateArray().Any(row =>
                    row.GetProperty("id").GetString() == expected.Id
                    && ReadSource(row.GetProperty("source")) == expected.Source
                    && !row.GetProperty("is_enabled").GetBoolean());
                if (!verified) throw new InvalidOperationException($"Disable was not persisted: {expected.Id}/{expected.Source}");
            }
            GD.Print($"{ModuleInit.LogTag} SaveSettings verified, disabled {succ.Count} mod(s)");
        }
        catch (Exception ex)
        {
            GD.PrintErr($"{ModuleInit.LogTag} SaveSettings failed: {ex}");
            fail.AddRange(succ);
            succ.Clear();
            settings.ModList.Clear();
            settings.ModList.AddRange(before);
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

        return new DisableResult(succ, fail, persistenceUncertain);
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

    private static ModSettings? TryGetModSettings()
    {
        try
        {
            var field = AccessTools.Field(typeof(ModManager), "_settings");
            return field?.GetValue(null) as ModSettings;
        }
        catch (Exception ex)
        {
            GD.PrintErr($"{ModuleInit.LogTag} Reflecting ModManager._settings failed: {ex}");
            return null;
        }
    }
}