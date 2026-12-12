using AutoModSubscriber.Compat;
using Wire = HandshakeFixtures;
using AutoModSubscriber.Disable;
using MegaCrit.Sts2.Core.Modding;
using MegaCrit.Sts2.Core.Saves;
using System.Globalization;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using AutoModSubscriber.Localization;
using AutoModSubscriber.Protocol;
using AutoModSubscriber.Subscribe;
using AutoModSubscriber.UI;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Platform.Steam;
using Steamworks;

int passed = 0, failed = 0;

void Check(bool condition, string message)
{
    if (!condition) throw new InvalidOperationException(message);
}

void Test(string name, Action body)
{
    try { body(); passed++; Console.WriteLine($"PASS {name}"); }
    catch (Exception exception) { failed++; Console.WriteLine($"FAIL {name}: {exception.Message}"); }
}

void SubscriptionTest(string name, Action<WorkshopSubscriber> body) => Test(name, () =>
{
    SteamUGC.Reset();
    using var subscriber = WorkshopSubscriber.Instance;
    body(subscriber);
});

SubscribeJob Submit(WorkshopSubscriber subscriber, ulong file = 100) => subscriber.Submit(new[] { ("Example", file) }).Single();
CallResult<RemoteStorageSubscribePublishedFileResult_t> LatestResult() => CallResult<RemoteStorageSubscribePublishedFileResult_t>.Instances.Last();
RemoteStorageSubscribePublishedFileResult_t Reply(EResult result, ulong file = 100) => new()
{ m_eResult = result, m_nPublishedFileId = new(file) };
const EItemState ready = EItemState.k_EItemStateSubscribed | EItemState.k_EItemStateInstalled;

Test("initial message carries the mod list directly", () =>
{
    var api = new HandshakeApi(typeof(Wire.Initial), null, null);
    var initial = Wire.Initial.Basic();
    Check(api.Mode == HandshakeApi.Format.Initial && api.HostMethod.Name == "Basic"
        && api.ClientMethod.Name == "Deserialize", "wrong initial hooks");
    Check(ReferenceEquals(api.HostMods(initial), initial.otherMods)
        && ReferenceEquals(api.RemoteMods(initial), initial.otherMods), "detached initial list");
});

Test("0.110.1 peer without handshake manager uses only the outer lobby message", () =>
{
    var api = new HandshakeApi(typeof(Wire.Nested), typeof(Wire.Peer), null);
    var initial = new Wire.Nested { versionInfo = Wire.Peer.LocalDefault() };
    Check(api.Mode == HandshakeApi.Format.Nested && api.HostMethod.Name == "Serialize"
        && api.ClientMethod.Name == "Deserialize" && api.HostMethod.DeclaringType == typeof(Wire.Nested)
        && api.ClientMethod.DeclaringType == typeof(Wire.Nested), "hooked unrelated peer records");
    api.HostMods(initial)!.Add("entry");
    Check(initial.versionInfo.otherMods!.Single() == "entry"
        && ReferenceEquals(api.RemoteMods(initial), initial.versionInfo.otherMods), "nested list not preserved");
});

Test("dedicated handshake wins when an initial message type still exists", () =>
{
    var api = new HandshakeApi(typeof(Wire.Nested), typeof(Wire.Peer), typeof(Wire.Manager));
    var localPeer = Wire.Peer.LocalDefault();
    var remotePeer = Wire.Peer.LocalDefault();
    Check(api.Mode == HandshakeApi.Format.Dedicated && api.HostMethod.Name == "LocalDefault"
        && api.ClientMethod.Name == "TryReadHandshakeMessage", "wrong handshake hooks");
    Check(ReferenceEquals(api.HostMods(localPeer), localPeer.otherMods)
        && ReferenceEquals(api.RemoteMods(new Wire.Result { remoteVersionInfo = remotePeer }), remotePeer.otherMods),
        "mixed up local and remote lists");
    Check(api.RemoteMods(new Wire.Result()) == null, "handshake without a peer reused a prior mapping");
});

var disabledCopy = new LocalCopy("1.0", Failed: false, Duplicate: false, Disabled: true, Loaded: false);
void Classify(string title, LocalModStatus expected, params LocalCopy[] copies) =>
    Test(title, () => Check(LocalModClassifier.Classify("1.0", copies) == expected, "Unexpected resolution"));
Classify("missing is eligible for subscription", LocalModStatus.Missing);
Classify("disabled is eligible for enable", LocalModStatus.Disabled, disabledCopy);
Classify("disabled wrong version is a conflict", LocalModStatus.VersionConflict, disabledCopy with { Version = "1.1" });
Classify("load failure is never a subscription", LocalModStatus.Failed, disabledCopy with { Failed = true });
Classify("duplicate sources are manual", LocalModStatus.Ambiguous, disabledCopy, disabledCopy);
Classify("native duplicate is manual", LocalModStatus.Ambiguous, disabledCopy with { Duplicate = true });
Classify("enabled but not loaded requires restart", LocalModStatus.Restart, disabledCopy with { Disabled = false });
Classify("loaded dependencies need no action", LocalModStatus.Loaded, disabledCopy with { Disabled = false, Loaded = true });

const ModSource local = ModSource.ModsDirectory, workshop = ModSource.SteamWorkshop;
const string backupFile = "AutoModSubscriber.before.json";
var requested = new ModMismatchAnalysis.Identity("Second-1.0", "Second", "1.0", true);
void SettingsTest(string title, Action<ModSettings, ISaveStore> body) => Test(title, () =>
{
    SaveManager.Instance = new();
    ModManager.Mods.Clear();
    ModManager.Mods.Add(new(new("First", "1.0"), local, ModLoadState.Loaded));
    ModManager.Mods.Add(new(new("Second", "1.0"), workshop, ModLoadState.Disabled, 12));
    var settings = ModDisableApplier.Settings;
    settings.ModList.Add(new() { Id = "First", Source = local, IsEnabled = true });
    settings.ModList.Add(new() { Id = "Second", Source = workshop, IsEnabled = false });
    ModDisableApplier.Manager.SaveSettings();
    body(settings, ModDisableApplier.Store);
});

SettingsTest("first backup survives multiple changes and is consumed once", (settings, store) =>
{
    Check(ModDisableApplier.Apply(["First"]).Succeeded.Count == 1, "disable failed");
    var first = store.ReadFile(backupFile);
    Check(InstalledMods.Enable([requested]).Succeeded.Count == 1, "enable failed");
    Check(first != null && store.ReadFile(backupFile) == first, "overwritten backup");
    Check(ModBackup.Restore() && !ModBackup.Available(), "restore failed");
    Check(!settings.IsModDisabled("First", local) && settings.IsModDisabled("Second", workshop), "wrong states");
    Check(!ModBackup.Restore(), "restored twice");
});

SettingsTest("restore disables only matching new Steam items", (settings, store) =>
{
    Check(ModBackup.Ensure([new("Added", 45), new("Unrelated", 83)]), "backup failed");
    ModManager.Mods.Add(new(new("Added", "1"), workshop, ModLoadState.AddedAtRuntime, 45));
    ModManager.Mods.Add(new(new("Unrelated", "1"), workshop, ModLoadState.AddedAtRuntime, 84));
    ModManager.Mods.Add(new(new("Added", "1"), local, ModLoadState.Loaded));
    Check(ModBackup.Restore(), "restore failed");
    Check(settings.IsModDisabled("Added", workshop) && !settings.IsModDisabled("Added", local)
        && !settings.IsModDisabled("Unrelated", workshop), "wrong source disabled");
});

SettingsTest("refuse an unreadable backup without writing settings", (settings, store) =>
{
    store.WriteFile(backupFile, "{");
    var before = store.ReadFile("settings.save");
    Check(InstalledMods.Enable([requested]).BackupFailed && !ModBackup.Restore(), "invalid backup accepted");
    Check(before == store.ReadFile("settings.save") && store.ReadFile(backupFile) == "{", "file changed");
});

SettingsTest("backup failure blocks disable", (settings, store) =>
{
    store.ReadOnly = true;
    Check(ModDisableApplier.Apply(["First"]).BackupFailed && !settings.IsModDisabled("First", local), "state changed");
});

SettingsTest("failed enable readback restores exact previous file", (settings, store) =>
{
    var before = store.ReadFile("settings.save");
    ModDisableApplier.Manager.CorruptNextSave = true;
    var result = InstalledMods.Enable([requested]);
    Check(result.Failed.Count == 1 && !result.PersistenceUncertain, "did not report failure");
    Check(before == store.ReadFile("settings.save") && settings.IsModDisabled("Second", workshop), "rollback failed");
});

SettingsTest("failed restore preserves backup for retry", (settings, store) =>
{
    ModDisableApplier.Apply(["First"]);
    ModDisableApplier.Manager.CorruptNextSave = true;
    Check(!ModBackup.Restore() && ModBackup.Available() && settings.IsModDisabled("First", local), "restore did not roll back");
    Check(ModBackup.Restore() && !settings.IsModDisabled("First", local), "retry failed");
});

SettingsTest("copy arriving between classification and enable prevents writes", (settings, store) =>
{
    ModManager.Mods.Add(new(new("Second", "1.0"), local, ModLoadState.DisabledDuplicate));
    Check(InstalledMods.Enable([requested]).Failed.Count == 1 && !ModBackup.Available(), "ambiguous enable");
});

Test("same ID with different versions is never an extra to disable", () =>
{
    var plan = ModMismatchAnalysis.Analyze(new[] { "Example-1.0.0" }, new[] { "Example-2.0.0" }, new[] { "Example" });
    Check(plan.VersionConflicts.Count == 1 && plan.Missing.Count == 0 && plan.Extra.Count == 0, "Version conflict leaked into actionable rows");
});

Test("Foo and Foo-Bar remain distinct without a host sidecar", () =>
{
    var plan = ModMismatchAnalysis.Analyze(new[] { "Foo-Bar-1.0.0" }, new[] { "Foo-1.0.0" }, new[] { "Foo" });
    Check(plan.VersionConflicts.Count == 0, "A known prefix swallowed a distinct remote ID");
    Check(plan.Missing.Single().Id == "Foo-Bar" && plan.Extra.Single().Id == "Foo", "Incorrect distinct identities");
});

foreach (bool known in new[] { false, true })
    Test($"prerelease suffix remains part of the version (known={known})", () =>
    {
        var identity = ModMismatchAnalysis.Parse("Example-1.2.3-beta", known ? new[] { "Example" } : Array.Empty<string>());
        Check(identity.Resolved && identity.Id == "Example" && identity.Version == "1.2.3-beta", "Prerelease split incorrectly");
    });

Test("hyphenated manifest ID without sidecar", () =>
{
    var identity = ModMismatchAnalysis.Parse("Example-Tools-1.2.3-beta", Array.Empty<string>());
    Check(identity.Resolved && identity.Id == "Example-Tools" && identity.Version == "1.2.3-beta", "Hyphenated ID was truncated");
});

Test("longest valid known ID wins", () =>
{
    var identity = ModMismatchAnalysis.Parse("Example-Tools-1.2.3-beta", new[] { "Example", "Example-Tools" });
    Check(identity.Resolved && identity.Id == "Example-Tools", "Longest manifest ID did not win");
});

Test("numeric ID ambiguity stays non-actionable", () =>
{
    var identity = ModMismatchAnalysis.Parse("Example-2-1.0.0", Array.Empty<string>());
    Check(!identity.Resolved, "An ambiguous numeric identity was guessed");
    var plan = ModMismatchAnalysis.Analyze(new[] { identity.Raw }, null, Array.Empty<string>());
    Check(plan.Unknown.Count == 1 && plan.Missing.Count == 0 && plan.Extra.Count == 0, "Unknown identity became actionable");
});

Test("a known numeric ID resolves an otherwise ambiguous entry", () =>
{
    var identity = ModMismatchAnalysis.Parse("Example-2-1.0.0", new[] { "Example-2" });
    Check(identity.Resolved && identity.Id == "Example-2" && identity.Version == "1.0.0", "Known numeric manifest ID was ignored");
});

Test("unparseable host identity stays non-actionable", () =>
{
    var plan = ModMismatchAnalysis.Analyze(new[] { "UnidentifiedEntry" }, null, Array.Empty<string>());
    Check(plan.Unknown.Count == 1 && plan.Missing.Count == 0 && plan.Extra.Count == 0, "Unparseable entry was accepted");
});

Test("null and duplicate differences are handled consistently", () =>
{
    var empty = ModMismatchAnalysis.Analyze(null, null, Array.Empty<string>());
    Check(empty.Missing.Count + empty.Extra.Count + empty.Unknown.Count + empty.VersionConflicts.Count == 0, "Null inputs produced rows");
    var duplicate = ModMismatchAnalysis.Analyze(new[] { "Example-1.0.0", "Example-1.0.0" }, null, new[] { "Example" });
    Check(duplicate.Missing.Count == 1, "Duplicate difference produced duplicate rows");
});

SubscriptionTest("active submissions reuse the job and one Steam request", subscriber =>
{
    var first = Submit(subscriber);
    var second = Submit(subscriber);
    Check(ReferenceEquals(first, second) && SteamUGC.SubscribeRequests.Count == 1, "An active request was duplicated");
});

SubscriptionTest("zero Workshop ID never invokes Steam", subscriber =>
{
    Check(subscriber.Submit(new[] { ("NoWorkshop", 0UL) }).Count == 0, "Zero ID created a job");
    Check(SteamUGC.SubscribeRequests.Count == 0, "Zero ID invoked Steam");
});

SubscriptionTest("failed subscription retries with a fresh job", subscriber =>
{
    var first = Submit(subscriber);
    LatestResult().Deliver(Reply(EResult.k_EResultAccessDenied));
    Check(first.State == SubscribeJobState.Failed && first.Completion.Task.IsCompletedSuccessfully && !first.Completion.Task.Result, "Failure did not finish the first job");
    var second = Submit(subscriber);
    Check(!ReferenceEquals(first, second) && !second.IsTerminal && SteamUGC.SubscribeRequests.Count == 2, "Failure could not be retried");
});

SubscriptionTest("subscription CallResult failure is immediate and cleaned up", subscriber =>
{
    var job = Submit(subscriber);
    var result = LatestResult();
    result.Deliver(Reply(EResult.k_EResultFail));
    Check(job.State == SubscribeJobState.Failed && result.IsDisposed, "Steam failure was not terminal or CallResult leaked");
});

SubscriptionTest("subscription I/O failure cannot be treated as success", subscriber =>
{
    var job = Submit(subscriber);
    var result = LatestResult();
    result.Deliver(Reply(EResult.k_EResultOK), ioFailure: true);
    Check(job.State == SubscribeJobState.Failed && job.Error == "Steam I/O error" && result.IsDisposed, "I/O failure was ignored");
});

SubscriptionTest("installed but unsubscribed content is not a successful subscription", subscriber =>
{
    SteamUGC.States[100] = EItemState.k_EItemStateInstalled;
    var job = Submit(subscriber);
    Check(!job.IsTerminal && SteamUGC.SubscribeRequests.Count == 1, "Installed cache falsely completed before subscribing");
    subscriber.Poll();
    Callback<ItemInstalled_t>.Emit(new() { m_nPublishedFileId = new(100) });
    Check(!job.IsTerminal, "Installed callback falsely completed an unsubscribed job");
});

SubscriptionTest("subscribed installed current content completes immediately", subscriber =>
{
    SteamUGC.States[100] = ready;
    var job = Submit(subscriber);
    Check(job.State == SubscribeJobState.Installed && job.Completion.Task.Result && SteamUGC.SubscribeRequests.Count == 0, "Ready content did not complete");
});

SubscriptionTest("installed terminal jobs are rechecked when content needs an update", subscriber =>
{
    SteamUGC.States[100] = ready;
    var first = Submit(subscriber);
    SteamUGC.States[100] = ready | EItemState.k_EItemStateNeedsUpdate;
    var second = Submit(subscriber);
    Check(!ReferenceEquals(first, second) && !second.IsTerminal && SteamUGC.SubscribeRequests.Count == 1, "Installed cache hid a newly required update");
});

SubscriptionTest("timeout disposes the native request and allows retry", subscriber =>
{
    var first = Submit(subscriber);
    var result = LatestResult();
    first.StartedAtMs = Environment.TickCount64 - WorkshopSubscriber.DefaultTimeoutMs - 1;
    subscriber.Poll();
    Check(first.State == SubscribeJobState.TimedOut && result.IsDisposed, "Timeout did not terminate and clean up");
    var second = Submit(subscriber);
    Check(!ReferenceEquals(first, second) && !second.IsTerminal, "Timed-out request could not be retried");
});

SubscriptionTest("queued callback from an old attempt cannot alter the retry", subscriber =>
{
    var first = Submit(subscriber);
    var oldResult = LatestResult();
    first.StartedAtMs = Environment.TickCount64 - WorkshopSubscriber.DefaultTimeoutMs - 1;
    subscriber.Poll();
    var second = Submit(subscriber);
    var newResult = LatestResult();
    oldResult.Deliver(Reply(EResult.k_EResultFail), forceQueued: true);
    oldResult.Deliver(Reply(EResult.k_EResultOK), forceQueued: true);
    Check(ReferenceEquals(subscriber.Get(100), second) && second.State == SubscribeJobState.Subscribing && !newResult.IsDisposed, "Stale callback altered or disposed the current request");
    newResult.Deliver(Reply(EResult.k_EResultOK));
    Check(second.State == SubscribeJobState.Downloading, "Current callback no longer works");
});

SubscriptionTest("download fallback is invoked only once", subscriber =>
{
    var job = Submit(subscriber);
    LatestResult().Deliver(Reply(EResult.k_EResultOK));
    job.StartedAtMs = Environment.TickCount64 - WorkshopSubscriber.KickAfterMs - 1;
    subscriber.Poll(); subscriber.Poll();
    Check(job.Kicked && SteamUGC.DownloadRequests.SequenceEqual(new[] { 100UL }), "Fallback download was not bounded");
});

SubscriptionTest("download progress and verified install complete the real state machine", subscriber =>
{
    var job = Submit(subscriber);
    var result = LatestResult();
    result.Deliver(Reply(EResult.k_EResultOK));
    SteamUGC.States[100] = EItemState.k_EItemStateSubscribed | EItemState.k_EItemStateDownloading;
    SteamUGC.Progress[100] = (25, 100);
    subscriber.Poll();
    Check(job.BytesDownloaded == 25 && job.BytesTotal == 100 && result.IsDisposed, "Progress or CallResult cleanup failed");
    Callback<DownloadItemResult_t>.Emit(new() { m_nPublishedFileId = new(100), m_eResult = EResult.k_EResultOK });
    Check(job.State == SubscribeJobState.WaitingInstall, "Download completion incorrectly skipped install verification");
    SteamUGC.States[100] = ready;
    Callback<ItemInstalled_t>.Emit(new() { m_nPublishedFileId = new(100) });
    Check(job.State == SubscribeJobState.Installed && job.Completion.Task.Result && subscriber.WaitAll(new[] { job }).IsCompleted, "Verified install did not finish the task");
});

SubscriptionTest("terminal jobs ignore later conflicting download callbacks", subscriber =>
{
    SteamUGC.States[100] = ready;
    var job = Submit(subscriber);
    Callback<DownloadItemResult_t>.Emit(new() { m_nPublishedFileId = new(100), m_eResult = EResult.k_EResultFail });
    job.Finish(SubscribeJobState.Failed, "late failure");
    Check(job.State == SubscribeJobState.Installed && job.Completion.Task.Result, "A terminal success was rewritten");
});

SubscriptionTest("Steam unavailability fails without a native call", subscriber =>
{
    SteamInitializer.Initialized = false;
    var job = Submit(subscriber);
    Check(job.State == SubscribeJobState.Failed && SteamUGC.SubscribeRequests.Count == 0, "Uninitialized Steam was called");
});

SubscriptionTest("dispose releases pending CallResults", subscriber =>
{
    Submit(subscriber);
    var result = LatestResult();
    subscriber.Dispose();
    Check(result.IsDisposed, "Pending native request survived disposal");
});

// Exercise the production localization code with the actual embedded JSON resources.
// Stub only the two environment lookups; no Godot runtime or game settings are touched.
string[] expectedLanguages =
{
    "eng", "ara", "zhs", "zht", "deu", "esp", "fra", "ind", "ita",
    "jpn", "kor", "pol", "ptb", "rus", "spa", "tha", "tur",
};
string[] expectedKeys =
{
    "Title", "Subtitle", "SectionMissingOnLocal", "SectionMissingOnHost",
    "BtnSubscribeAll", "BtnDisableSelected", "BtnClose", "BtnOpenWorkshop", "BtnSubscribeOne",
    "StatePending", "StateSubscribing", "StateDownloading", "StateWaitingInstall", "StateInstalled",
    "StateFailed", "StateTimedOut", "StateNoWorkshopId", "HintHostNotInstalled",
    "HintHostHasModNoWorkshop", "HintSteamUnavailable", "HintSubscribeDone", "HintDisableDone",
    "BtnRetry", "HintDisablePersistenceUncertain", "SectionVersionConflict", "VersionConflictLine",
    "HintVersionConflict", "HintUnknownIdentity", "EmptySection",
    "SectionDisabled", "SectionFailed", "BtnEnable", "BtnEnableAll", "StateNotInstalled",
    "StateRestart", "StateNotVerified", "HintFailed", "HintEnabled", "HintBackupFailed",
    "BtnRestore", "HintRestoreDone", "HintRestoreFailed", "HintBackup", "HintAmbiguous",
    "HintRestart", "HintRestoreBusy", "HintRestoreConfirm", "BtnConfirmRestore", "BtnCancel",
};
var expectedKeySet = expectedKeys.ToHashSet(StringComparer.Ordinal);
var stringGetters = typeof(DialogStrings).GetProperties(BindingFlags.Public | BindingFlags.Static)
    .Where(property => property.PropertyType == typeof(string) && property.Name != nameof(DialogStrings.CurrentLanguage))
    .ToArray();
const string resourcePrefix = "AutoModSubscriber.Localization.";

void LocalizationTest(string name, Action body) => Test(name, () =>
{
    Godot.OS.Reset();
    LocManager.Reset();
    try { body(); }
    finally { Godot.OS.Reset(); LocManager.Reset(); }
});

Test($"localization exposes exactly the {expectedLanguages.Length} game languages and {expectedKeys.Length} shared getters", () =>
{
    Check(LocalizationCatalog.SupportedLanguages.Count == expectedLanguages.Length
        && expectedLanguages.ToHashSet(StringComparer.Ordinal).SetEquals(LocalizationCatalog.SupportedLanguages),
        "Supported language inventory changed or contains duplicates");
    Check(stringGetters.Length == expectedKeys.Length && expectedKeySet.SetEquals(stringGetters.Select(property => property.Name)),
        "A shared UI getter is missing, duplicated, or absent from the catalog contract");
});

Test("all 17 localization resources are embedded under the production resource names", () =>
{
    var embedded = typeof(LocalizationCatalog).Assembly.GetManifestResourceNames()
        .Where(name => name.StartsWith(resourcePrefix, StringComparison.Ordinal)).ToArray();
    Check(embedded.Length == expectedLanguages.Length
        && expectedLanguages.Select(language => resourcePrefix + language + ".json").ToHashSet(StringComparer.Ordinal).SetEquals(embedded),
        "Embedded resource inventory is incomplete or has unexpected logical names");
});

foreach (string language in expectedLanguages)
{
    Test($"{language} embedded catalog has exactly {expectedKeys.Length} unique nonempty keys without loader fallback", () =>
    {
        using var stream = typeof(LocalizationCatalog).Assembly.GetManifestResourceStream(resourcePrefix + language + ".json");
        Check(stream != null, "Catalog was not embedded");
        using var document = JsonDocument.Parse(stream!);
        var properties = document.RootElement.EnumerateObject().ToArray();
        Check(properties.Length == expectedKeys.Length && expectedKeySet.SetEquals(properties.Select(property => property.Name)),
            "JSON keys are missing, unexpected, or duplicated");
        var loaded = LocalizationCatalog.GetCatalog(language);
        Check(loaded.Count == expectedKeys.Length && expectedKeySet.SetEquals(loaded.Keys), "Catalog loader silently fell back or lost keys");
        foreach (var property in properties)
        {
            Check(property.Value.ValueKind == JsonValueKind.String, property.Name + " is not a string");
            string? value = property.Value.GetString();
            Check(!string.IsNullOrWhiteSpace(value), property.Name + " is empty");
            Check(loaded[property.Name] == value && LocalizationCatalog.Get(language, property.Name) == value,
                property.Name + " differs from the embedded resource");
        }
    });

    Test($"{language} every template has the required placeholders and formats opaque arguments intact", () =>
    {
        object[] probes = { "AMS-Mod-12", "1.2.3-beta", "9.8.7" };
        foreach (var (key, template) in LocalizationCatalog.GetCatalog(language))
        {
            int[] required = key switch
            {
                "HintSubscribeDone" or "HintDisableDone" or "HintEnabled" => new[] { 0, 1 },
                "VersionConflictLine" => new[] { 0, 1, 2 },
                _ => Array.Empty<int>(),
            };
            var parsed = CompositeFormat.Parse(template);
            Check(parsed.MinimumArgumentCount == required.Length, key + " has missing or extra format arguments");
            var actual = Regex.Matches(template, @"(?<!\{)\{(\d+)(?:,[^}:]+)?(?::[^}]+)?\}(?!\})")
                .Cast<Match>().Select(match => int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture)).Order().ToArray();
            Check(actual.SequenceEqual(required), key + " dropped, repeated, or changed a placeholder index");
            string result = LocalizationCatalog.Format(language, key, probes);
            foreach (int argument in required)
            {
                string token = (string)probes[argument];
                Check(result.Split(token, StringSplitOptions.None).Length == 2, key + " did not preserve argument " + argument);
                if (language == "ara")
                    Check(result.Contains("\u2068" + token + "\u2069", StringComparison.Ordinal), key + " did not isolate an Arabic argument");
            }
            Check(result.Count(character => character == '\u2068') == (language == "ara" ? required.Length : 0)
                && result.Count(character => character == '\u2069') == (language == "ara" ? required.Length : 0),
                key + " contains missing, unbalanced, or unexpected bidi isolates");
        }
    });

    if (language != "eng")
        Test($"{language} has no complete English placeholder entries", () =>
        {
            var english = LocalizationCatalog.GetCatalog("eng");
            foreach (var (key, value) in LocalizationCatalog.GetCatalog(language))
                Check(!string.Equals(Regex.Replace(value, @"\s+", " ").Trim(),
                    Regex.Replace(english[key], @"\s+", " ").Trim(), StringComparison.OrdinalIgnoreCase),
                    key + " still contains the entire English entry");
        });

    Test($"game language {language} accepts case and surrounding whitespace", () =>
    {
        Check(LocalizationCatalog.NormalizeLanguage(language) == language, "Game code changed");
        Check(LocalizationCatalog.NormalizeLanguage("  " + language.ToUpperInvariant() + "  ") == language, "Case or whitespace was not normalized");
        Check(LocalizationCatalog.NormalizeLanguage(LocalizationCatalog.NormalizeLanguage(language)) == language, "Normalization is not stable");
    });

    LocalizationTest($"shared dialog getters and status labels follow game language {language} without consulting OS", () =>
    {
        LocManager.Instance = new LocManager { Language = language };
        Godot.OS.Locale = language == "ara" ? "en-US" : "ar-SA";
        Godot.OS.ThrowOnGetLocale = true;
        Check(DialogStrings.CurrentLanguage == language, "Game setting did not win");
        Check(DialogStrings.IsRightToLeft == (language == "ara"), "Incorrect UI direction");
        foreach (var property in stringGetters)
            Check((string?)property.GetValue(null) == LocalizationCatalog.Get(language, property.Name), property.Name + " uses the wrong language");
        foreach (var state in Enum.GetValues<SubscribeJobState>())
        {
            string key = state switch
            {
                SubscribeJobState.Pending => "StatePending", SubscribeJobState.Subscribing => "StateSubscribing",
                SubscribeJobState.Downloading => "StateDownloading", SubscribeJobState.WaitingInstall => "StateWaitingInstall",
                SubscribeJobState.Installed => "StateInstalled", SubscribeJobState.Failed => "StateFailed",
                SubscribeJobState.TimedOut => "StateTimedOut", _ => throw new InvalidOperationException("Add the new state to the test contract"),
            };
            Check(DialogStrings.FormatStatus(state) == LocalizationCatalog.Get(language, key), "Wrong localized status for " + state);
        }
        Check(DialogStrings.FormatStatus((SubscribeJobState)int.MaxValue) == "?", "Unknown state fallback changed");
        Check(DialogStrings.Format("VersionConflictLine", "ID-Example", "1.0", "2.0")
            == LocalizationCatalog.Format(language, "VersionConflictLine", "ID-Example", "1.0", "2.0"), "UI formatter bypassed the selected language");
        Check(Godot.OS.GetLocaleCalls == 0, "An available game language still queried the OS");
    });
}

foreach (var (culture, expected) in new (string, string)[]
{
    ("en_US", "eng"), ("EN-gb", "eng"), ("ar-SA", "ara"), ("de-DE", "deu"),
    ("fr-FR", "fra"), ("id-ID", "ind"), ("it-IT", "ita"), ("ja-JP", "jpn"),
    ("ko-KR", "kor"), ("pl-PL", "pol"), ("pt-BR", "ptb"), ("pt-PT", "ptb"),
    ("ru-RU", "rus"), ("th-TH", "tha"), ("tr-TR", "tur"),
    ("zh", "zhs"), ("zh-CN", "zhs"), ("zh-SG", "zhs"),
    ("zh-TW", "zht"), ("zh-HK", "zht"), ("zh-MO", "zht"),
    (" zh_Hans_CN ", "zhs"), ("ZH-hANT-tW", "zht"), ("zh-Hans-TW", "zhs"), ("zh-Hant-CN", "zht"),
    ("zh-Hans", "zhs"), ("zh-Hant", "zht"), ("es", "spa"), ("es-ES", "spa"),
    ("ES_es", "spa"), ("es-419", "esp"), ("es-MX", "esp"), ("es-AR", "esp"), ("es-CL", "esp"),
})
    Test($"OS culture {culture} maps to {expected}", () =>
        Check(LocalizationCatalog.NormalizeLanguage(culture) == expected, "Culture mapped to the wrong game language"));

Test("language resolution uses game setting first and only empty settings fall back to OS", () =>
{
    Check(LocalizationCatalog.ResolveLanguage("fra", "zh-TW") == "fra", "OS overrode a game setting");
    Check(LocalizationCatalog.ResolveLanguage("unsupported", "ar-SA") == "eng", "Unknown nonempty game setting used OS instead of stable English fallback");
    Check(LocalizationCatalog.ResolveLanguage(null, "zh-Hant") == "zht", "Null game setting ignored OS");
    Check(LocalizationCatalog.ResolveLanguage(" \t", "es-419") == "esp", "Whitespace game setting ignored OS");
});

Test("unknown and missing language codes fall back stably to English", () =>
{
    foreach (string? language in new[] { null, "", "  ", "qaa", "unknown-ZZ", "english", "zht-unknown" })
    {
        Check(LocalizationCatalog.NormalizeLanguage(language) == "eng", "Unknown language did not fall back");
        Check(LocalizationCatalog.NormalizeLanguage(LocalizationCatalog.NormalizeLanguage(language)) == "eng", "Fallback is not stable");
    }
    Check(LocalizationCatalog.Get("unsupported", "Title") == LocalizationCatalog.Get("eng", "Title"), "Unknown catalog does not use English");
    Check(LocalizationCatalog.Get("zht", "UnknownLocalizationKey") == "UnknownLocalizationKey", "Missing key fallback changed");
    Check(LocalizationCatalog.Format("ara", "UnknownLocalizationKey", "ID") == "UnknownLocalizationKey", "Missing formatted key fallback changed");
});

LocalizationTest("dialog language falls back to OS when LocManager is absent", () =>
{
    LocManager.Instance = null;
    Godot.OS.Locale = "zh-TW";
    Check(DialogStrings.CurrentLanguage == "zht" && Godot.OS.GetLocaleCalls == 1, "Absent manager did not use OS");
});

LocalizationTest("dialog language falls back to OS when localization initialization throws", () =>
{
    LocManager.ThrowOnInstanceGet = true;
    Godot.OS.Locale = "de-DE";
    Check(DialogStrings.CurrentLanguage == "deu" && Godot.OS.GetLocaleCalls == 1, "Early localization failure did not use OS");
});

LocalizationTest("blank game language uses OS while unknown nonempty game language remains English", () =>
{
    LocManager.Instance = new LocManager { Language = "  " };
    Godot.OS.Locale = "es-419";
    Check(DialogStrings.CurrentLanguage == "esp" && Godot.OS.GetLocaleCalls == 1, "Blank game language did not use OS");
    LocManager.Instance.Language = "qaa";
    Check(DialogStrings.CurrentLanguage == "eng" && Godot.OS.GetLocaleCalls == 1, "Unknown game language unexpectedly queried OS");
});

LocalizationTest("dialog locale lookup failures safely fall back to English", () =>
{
    LocManager.Instance = null;
    Godot.OS.ThrowOnGetLocale = true;
    Check(DialogStrings.CurrentLanguage == "eng" && DialogStrings.Title == LocalizationCatalog.Get("eng", "Title"), "OS error escaped or selected the wrong fallback");
});

LocalizationTest("dialog getters reflect language changes without a stale language cache", () =>
{
    LocManager.Instance = new LocManager { Language = "fra" };
    Check(DialogStrings.Title == LocalizationCatalog.Get("fra", "Title"), "Initial language incorrect");
    LocManager.Instance.Language = "zht";
    Check(DialogStrings.Title == LocalizationCatalog.Get("zht", "Title"), "Changed game language was cached");
    LocManager.Instance.Language = null;
    Godot.OS.Locale = "ar-SA";
    Check(DialogStrings.IsRightToLeft && DialogStrings.Title == LocalizationCatalog.Get("ara", "Title"), "OS fallback after changing settings was cached");
});

Test("only Arabic language codes enable RTL", () =>
{
    foreach (string language in new[] { "ara", "ARA", "ar", "ar-SA", " ar_EG " })
        Check(LocalizationCatalog.IsRightToLeft(language), "Arabic alias lost RTL: " + language);
    foreach (string language in expectedLanguages.Where(language => language != "ara").Append("unknown").Append("he-IL"))
        Check(!LocalizationCatalog.IsRightToLeft(language), "Unsupported or LTR language enabled RTL: " + language);
});

Test("formatting keeps invariant numeric values and isolates every Arabic argument", () =>
{
    var priorCulture = CultureInfo.CurrentCulture;
    try
    {
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("fr-FR");
        string arabic = LocalizationCatalog.Format("ar-SA", "HintSubscribeDone", 12.5m, 7);
        Check(arabic.Contains("\u206812.5\u2069", StringComparison.Ordinal)
            && arabic.Contains("\u20687\u2069", StringComparison.Ordinal), "Arabic counts were not invariant and individually isolated");
        string french = LocalizationCatalog.Format("fra", "HintSubscribeDone", 12.5m, 7);
        Check(french.Contains("12.5", StringComparison.Ordinal) && !french.Contains("12,5", StringComparison.Ordinal)
            && !french.Contains('\u2068') && !french.Contains('\u2069'), "LTR numeric formatting changed or received RTL isolates");
    }
    finally { CultureInfo.CurrentCulture = priorCulture; }
});

Console.WriteLine($"RESULT {passed} passed, {failed} failed");
return failed == 0 ? 0 : 1;
