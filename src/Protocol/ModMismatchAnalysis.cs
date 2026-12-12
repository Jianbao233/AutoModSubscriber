using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace AutoModSubscriber.Protocol;

/// <summary>Classifies handshake differences before offering any destructive action.</summary>
public static class ModMismatchAnalysis
{
    private static readonly Regex VersionSuffix = new(
        @"^[vV]?[0-9]+(?:\.[0-9]+)*(?:-[0-9A-Za-z-]+(?:\.[0-9A-Za-z-]+)*)?(?:\+[0-9A-Za-z-]+(?:\.[0-9A-Za-z-]+)*)?$",
        RegexOptions.CultureInvariant);
    public sealed record Identity(string Raw, string Id, string Version, bool Resolved);
    public sealed record VersionConflict(Identity Host, Identity Local);
    public sealed record Result(
        IReadOnlyList<Identity> Missing, IReadOnlyList<Identity> Extra,
        IReadOnlyList<VersionConflict> VersionConflicts, IReadOnlyList<Identity> Unknown);

    public static Identity Parse(string raw, IEnumerable<string> knownIds)
    {
        raw ??= string.Empty;
        // Real manifest IDs take precedence over guesses, including IDs containing hyphens.
        string? known = knownIds.Where(id => !string.IsNullOrEmpty(id)
                && (raw == id || (raw.StartsWith(id + "-", StringComparison.Ordinal)
                    && VersionSuffix.IsMatch(raw[(id.Length + 1)..]))))
            .OrderByDescending(id => id.Length).FirstOrDefault();
        if (known != null)
            return new Identity(raw, known, raw.Length == known.Length ? "" : raw[(known.Length + 1)..], true);

        // For a host without a sidecar, accept only one unambiguous numeric version suffix.
        // Do not split at the final hyphen: 1.2.3-beta is a single version.
        var candidates = new List<int>();
        for (int i = 1; i < raw.Length - 1; i++)
        {
            if (raw[i] != '-') continue;
            if (VersionSuffix.IsMatch(raw[(i + 1)..]))
                candidates.Add(i);
        }
        if (candidates.Count == 1)
        {
            int split = candidates[0];
            return new Identity(raw, raw[..split], raw[(split + 1)..], true);
        }
        return new Identity(raw, raw, "", false);
    }

    public static Result Analyze(IEnumerable<string>? missingOnLocal, IEnumerable<string>? missingOnHost, IEnumerable<string> knownIds)
    {
        var ids = knownIds.Distinct(StringComparer.Ordinal).ToArray();
        var host = (missingOnLocal ?? Array.Empty<string>()).Distinct(StringComparer.Ordinal).Select(raw => Parse(raw, ids)).ToList();
        var local = (missingOnHost ?? Array.Empty<string>()).Distinct(StringComparer.Ordinal).Select(raw => Parse(raw, ids)).ToList();
        var conflicts = new List<VersionConflict>();
        foreach (var remote in host.Where(x => x.Resolved))
        {
            var ours = local.FirstOrDefault(x => x.Resolved && x.Id == remote.Id);
            if (ours != null) conflicts.Add(new VersionConflict(remote, ours));
        }
        var conflictIds = conflicts.Select(x => x.Host.Id).ToHashSet(StringComparer.Ordinal);
        return new Result(
            host.Where(x => x.Resolved && !conflictIds.Contains(x.Id)).ToList(),
            local.Where(x => x.Resolved && !conflictIds.Contains(x.Id)).ToList(),
            conflicts, host.Concat(local).Where(x => !x.Resolved).ToList());
    }
}
