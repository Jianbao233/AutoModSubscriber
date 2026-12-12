using AutoModSubscriber.Protocol;
using MegaCrit.Sts2.Core.Modding;
using static AutoModSubscriber.Disable.ModDisableApplier;
using static AutoModSubscriber.Protocol.ModMismatchAnalysis;

namespace AutoModSubscriber.Disable;

internal static class InstalledMods
{
    internal static LocalModStatus Inspect(Identity wanted, out Mod? mod)
    {
        var copies = ModManager.Mods.Where(m => m.manifest?.id == wanted.Id).ToList();
        mod = copies.Count == 1 ? copies[0] : null;
        return LocalModClassifier.Classify(wanted.Version,
            copies.Select(m => new LocalCopy(m.manifest!.version ?? "", m.state == ModLoadState.Failed,
                m.state == ModLoadState.DisabledDuplicate, Settings.IsModDisabled(m),
                m.state == ModLoadState.Loaded)).ToList());
    }

    internal static DisableResult Enable(IEnumerable<Identity> selected)
    {
        List<Switch> changes = [];
        List<string> rejected = [];
        foreach (var wanted in selected.DistinctBy(m => m.Id))
        {
            // Recheck on click. A Workshop installation may have arrived while the dialog was open.
            if (Inspect(wanted, out var mod) == LocalModStatus.Disabled && mod != null)
                changes.Add(new Switch(wanted.Id, mod.modSource, true));
            else rejected.Add(wanted.Id);
        }
        var result = ApplyChanges(changes);
        result.Failed.AddRange(rejected);
        return result;
    }
}
