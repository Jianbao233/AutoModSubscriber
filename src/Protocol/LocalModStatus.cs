namespace AutoModSubscriber.Protocol;

internal enum LocalModStatus { Missing, Disabled, Restart, Failed, VersionConflict, Ambiguous, Loaded }

internal sealed record LocalCopy(string Version, bool Failed, bool Duplicate, bool Disabled, bool Loaded);

internal static class LocalModClassifier
{
    internal static LocalModStatus Classify(string version, IReadOnlyList<LocalCopy> copies)
    {
        if (copies.Count == 0) return LocalModStatus.Missing;
        // The native loader may choose a different source after a restart. Never choose for the player.
        if (copies.Count != 1 || copies[0].Duplicate) return LocalModStatus.Ambiguous;
        var copy = copies[0];
        if (version.Length > 0 && version != copy.Version) return LocalModStatus.VersionConflict;
        if (copy.Failed) return LocalModStatus.Failed;
        if (copy.Disabled) return LocalModStatus.Disabled;
        return copy.Loaded ? LocalModStatus.Loaded : LocalModStatus.Restart;
    }
}
