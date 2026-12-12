using AutoModSubscriber.Disable;
using AutoModSubscriber.Protocol;
using Godot;
using MegaCrit.Sts2.Core.Modding;
using static AutoModSubscriber.Protocol.ModMismatchAnalysis;

namespace AutoModSubscriber.Subscribe;

/// <summary>Keep polling even when the user dismisses the dialog. All settings changes run on the game thread.</summary>
internal static class SubscriptionChecks
{
    private sealed record Check(Identity Wanted, SubscribeJob Job)
    {
        internal long? InstalledAt;
        internal bool Complete;
        internal bool Verified;
    }

    private static readonly Dictionary<(Identity Wanted, ulong FileId), Check> Checks = [];
    private static bool _scheduled;
    internal static bool Busy => Checks.Values.Any(c => !c.Complete);

    internal static bool Start(SceneTree tree, IReadOnlyList<(Identity Wanted, ulong FileId)> items)
    {
        if (!ModBackup.Ensure(items.Select(i => new ModBackup.Request(i.Wanted.Id, i.FileId)))) return false;
        // A Workshop item can contain several manifests. Download once, verify each identity.
        foreach (var group in items.GroupBy(i => i.FileId))
        {
            var job = WorkshopSubscriber.Instance.Submit([(group.First().Wanted.Id, group.Key)]).Single();
            foreach (var item in group)
                Checks[item] = new(item.Wanted, job);
        }
        if (!_scheduled) Schedule(tree);
        return true;
    }

    internal static SubscribeJob? Find(Identity wanted, ulong fileId, out bool pending, out bool verified)
    {
        pending = verified = false;
        if (!Checks.TryGetValue((wanted, fileId), out var check)) return null;
        pending = !check.Complete;
        verified = check.Verified;
        return check.Job;
    }

    internal static void ClearFinished()
    {
        if (!Busy) Checks.Clear();
    }

    private static void Schedule(SceneTree tree)
    {
        _scheduled = true;
        tree.CreateTimer(0.25).Timeout += () =>
        {
            _scheduled = false;
            try
            {
                WorkshopSubscriber.Instance.Poll();
                foreach (var check in Checks.Values.Where(c => !c.Complete && c.Job.IsTerminal).ToList())
                {
                    if (check.Job.State != SubscribeJobState.Installed) { check.Complete = true; continue; }

                    // Steam may finish before the game's ItemInstalled callback registers the manifest.
                    check.InstalledAt ??= System.Environment.TickCount64;
                    var status = InstalledMods.Inspect(check.Wanted, out var mod);
                    if (status == LocalModStatus.Missing && System.Environment.TickCount64 - check.InstalledAt < 5000) continue;
                    check.Complete = true;
                    if (mod?.modSource == ModSource.SteamWorkshop && ModBackup.WorkshopId(mod) == check.Job.FileId
                        && status is LocalModStatus.Disabled or LocalModStatus.Restart or LocalModStatus.Loaded)
                    {
                        var result = ModDisableApplier.ApplyChanges([new(check.Wanted.Id, mod.modSource, true)]);
                        check.Verified = result.Succeeded.Count == 1;
                    }
                    GD.Print($"{ModuleInit.LogTag} Installed {check.Wanted.Id}: local={status}, enabled verified={check.Verified}");
                }
            }
            catch (Exception ex)
            {
                GD.PrintErr($"{ModuleInit.LogTag} Subscription check failed: {ex}");
                foreach (var check in Checks.Values.Where(c => c.Job.IsTerminal)) check.Complete = true;
            }
            if (Busy) Schedule(tree);
        };
    }
}
