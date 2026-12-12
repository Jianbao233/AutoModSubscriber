using System.Text.Json;
using AutoModSubscriber.Compat;
using AutoModSubscriber.Protocol;
using Godot;
using MegaCrit.Sts2.Core.Modding;
using static AutoModSubscriber.Disable.ModDisableApplier;

namespace AutoModSubscriber.Disable;

/// <summary>Keep the first snapshot until a verified restore. No game files or subscriptions are removed.</summary>
internal static class ModBackup
{
    internal record Request(string Id, ulong FileId);
    private record Snapshot(int Schema, List<Switch> Before, List<Request> Requested);
    private const string FileName = "AutoModSubscriber.before.json";

    // The native API is account-scoped. Older games use the same store as settings.save.
    private sealed class Storage
    {
        private readonly object? _native;
        internal Storage()
        {
            var type = typeof(ModManager).Assembly.GetType("MegaCrit.Sts2.Core.Modding.ModStorage");
            if (type != null) _native = type.GetMethod("For")?.Invoke(null, [ModuleInit.ModId])
                ?? throw new InvalidOperationException("ModStorage unavailable");
        }

        private object? Call(string name, params object[] args) =>
            _native!.GetType().GetMethod(name)!.Invoke(_native, args);
        internal bool Exists => _native == null ? Store.FileExists(FileName) : Call("Exists", FileName) is true;
        internal string? Read() => _native == null ? Store.ReadFile(FileName) : (string?)Call("ReadText", FileName);
        internal void Write(string data)
        {
            if (_native == null) Store.WriteFile(FileName, data);
            else if (Call("WriteText", FileName, data) is not true) throw new IOException("Backup write failed");
            if (Read() != data) throw new IOException("Backup verification failed");
        }
        internal void Delete()
        {
            if (_native == null) Store.DeleteFile(FileName);
            else if (Call("Delete", FileName) is not true) throw new IOException("Backup deletion failed");
            if (Exists) throw new IOException("Backup still present");
        }
    }

    internal static bool Available()
    {
        try { return new Storage().Exists; }
        catch (Exception ex) { GD.PrintErr($"{ModuleInit.LogTag} Backup unavailable: {ex}"); return false; }
    }

    private static Snapshot ReadSnapshot(Storage storage)
    {
        var snapshot = JsonSerializer.Deserialize<Snapshot>(storage.Read() ?? throw new IOException("Backup unreadable"));
        if (snapshot is not { Schema: 1, Before.Count: > 0, Requested: not null }
            || snapshot.Before.Any(s => string.IsNullOrWhiteSpace(s.Id) || !Enum.IsDefined(s.Source))
            || snapshot.Before.DistinctBy(s => (s.Id, s.Source)).Count() != snapshot.Before.Count
            || snapshot.Requested.Any(r => string.IsNullOrWhiteSpace(r.Id) || r.FileId == 0))
            throw new InvalidDataException("Invalid mod settings backup");
        return snapshot;
    }

    internal static bool Ensure(IEnumerable<Request>? requests = null)
    {
        try
        {
            var storage = new Storage();
            bool changed = !storage.Exists;
            Snapshot snapshot;
            if (!changed) snapshot = ReadSnapshot(storage);
            else
            {
                var settings = Settings;
                var before = settings.ModList.Select(m => (m.Id, m.Source))
                    .Concat(ModManager.Mods.Where(m => !string.IsNullOrWhiteSpace(m.manifest?.id))
                        .Select(m => (Id: m.manifest!.id!, Source: m.modSource))).Distinct()
                    .Select(k => new Switch(k.Id, k.Source, !settings.IsModDisabled(k.Id, k.Source))).ToList();
                if (before.Count == 0) throw new InvalidDataException("No mods discovered");
                snapshot = new Snapshot(1, before, []);
            }
            foreach (var request in requests ?? [])
                if (!snapshot.Requested.Contains(request))
                {
                    snapshot.Requested.Add(request);
                    changed = true;
                }
            if (changed) storage.Write(JsonSerializer.Serialize(snapshot));
            return true;
        }
        catch (Exception ex)
        {
            GD.PrintErr($"{ModuleInit.LogTag} Could not preserve mod switches: {ex}");
            return false;
        }
    }

    internal static ulong WorkshopId(Mod mod) =>
        GameApi.WorkshopId(mod) ?? HostInitialInfoSidecarPatch.ExtractFileIdFromPath(mod.path);

    internal static bool Restore()
    {
        try
        {
            var storage = new Storage();
            var snapshot = ReadSnapshot(storage);
            var changes = snapshot.Before.ToList();
            // Never disable unrelated items installed later or a local copy with the same id.
            foreach (var mod in ModManager.Mods.Where(m => m.modSource == ModSource.SteamWorkshop))
            {
                var id = mod.manifest?.id;
                if (string.IsNullOrEmpty(id) || changes.Any(c => c.Id == id && c.Source == mod.modSource)) continue;
                if (snapshot.Requested.Contains(new Request(id, WorkshopId(mod))))
                    changes.Add(new Switch(id, mod.modSource, false));
            }
            if (ApplyChanges(changes, restoring: true).Failed.Count > 0) return false;
            storage.Delete();
            return true;
        }
        catch (Exception ex)
        {
            GD.PrintErr($"{ModuleInit.LogTag} Restore failed: {ex}");
            return false;
        }
    }
}
