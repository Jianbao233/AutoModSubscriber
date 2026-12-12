using AutoModSubscriber.Localization;
using AutoModSubscriber.Subscribe;
using Godot;

namespace AutoModSubscriber.UI;

/// <summary>Shared strings for every game-version implementation; game setting takes precedence.</summary>
internal static class DialogStrings
{
    public static string CurrentLanguage
    {
        get
        {
            string? language = null;
            try { language = MegaCrit.Sts2.Core.Localization.LocManager.Instance?.Language; }
            catch { /* Localization may not be initialized during early errors. */ }
            string? systemLocale = null;
            if (string.IsNullOrWhiteSpace(language))
                try { systemLocale = OS.GetLocale(); } catch { }
            return LocalizationCatalog.ResolveLanguage(language, systemLocale);
        }
    }
    public static bool IsRightToLeft => LocalizationCatalog.IsRightToLeft(CurrentLanguage);
    private static string Get(string key) => LocalizationCatalog.Get(CurrentLanguage, key);
    public static string Format(string key, params object[] arguments) =>
        LocalizationCatalog.Format(CurrentLanguage, key, arguments);

    public static string Title => Get(nameof(Title));
    public static string Subtitle => Get(nameof(Subtitle));
    public static string SectionMissingOnLocal => Get(nameof(SectionMissingOnLocal));
    public static string SectionMissingOnHost => Get(nameof(SectionMissingOnHost));
    public static string BtnSubscribeAll => Get(nameof(BtnSubscribeAll));
    public static string BtnDisableSelected => Get(nameof(BtnDisableSelected));
    public static string BtnClose => Get(nameof(BtnClose));
    public static string BtnOpenWorkshop => Get(nameof(BtnOpenWorkshop));
    public static string BtnSubscribeOne => Get(nameof(BtnSubscribeOne));
    public static string StatePending => Get(nameof(StatePending));
    public static string StateSubscribing => Get(nameof(StateSubscribing));
    public static string StateDownloading => Get(nameof(StateDownloading));
    public static string StateWaitingInstall => Get(nameof(StateWaitingInstall));
    public static string StateInstalled => Get(nameof(StateInstalled));
    public static string StateFailed => Get(nameof(StateFailed));
    public static string StateTimedOut => Get(nameof(StateTimedOut));
    public static string StateNoWorkshopId => Get(nameof(StateNoWorkshopId));
    public static string HintHostNotInstalled => Get(nameof(HintHostNotInstalled));
    public static string HintHostHasModNoWorkshop => Get(nameof(HintHostHasModNoWorkshop));
    public static string HintSteamUnavailable => Get(nameof(HintSteamUnavailable));
    public static string HintSubscribeDone => Get(nameof(HintSubscribeDone));
    public static string HintDisableDone => Get(nameof(HintDisableDone));
    public static string BtnRetry => Get(nameof(BtnRetry));
    public static string HintDisablePersistenceUncertain => Get(nameof(HintDisablePersistenceUncertain));
    public static string SectionVersionConflict => Get(nameof(SectionVersionConflict));
    public static string VersionConflictLine => Get(nameof(VersionConflictLine));
    public static string HintVersionConflict => Get(nameof(HintVersionConflict));
    public static string HintUnknownIdentity => Get(nameof(HintUnknownIdentity));
    public static string EmptySection => Get(nameof(EmptySection));
    public static string SectionDisabled => Get(nameof(SectionDisabled));
    public static string SectionFailed => Get(nameof(SectionFailed));
    public static string BtnEnable => Get(nameof(BtnEnable));
    public static string BtnEnableAll => Get(nameof(BtnEnableAll));
    public static string StateNotInstalled => Get(nameof(StateNotInstalled));
    public static string StateRestart => Get(nameof(StateRestart));
    public static string StateNotVerified => Get(nameof(StateNotVerified));
    public static string HintFailed => Get(nameof(HintFailed));
    public static string HintEnabled => Get(nameof(HintEnabled));
    public static string HintBackupFailed => Get(nameof(HintBackupFailed));
    public static string BtnRestore => Get(nameof(BtnRestore));
    public static string HintRestoreDone => Get(nameof(HintRestoreDone));
    public static string HintRestoreFailed => Get(nameof(HintRestoreFailed));
    public static string HintBackup => Get(nameof(HintBackup));
    public static string HintAmbiguous => Get(nameof(HintAmbiguous));
    public static string HintRestart => Get(nameof(HintRestart));
    public static string HintRestoreBusy => Get(nameof(HintRestoreBusy));
    public static string HintRestoreConfirm => Get(nameof(HintRestoreConfirm));
    public static string BtnConfirmRestore => Get(nameof(BtnConfirmRestore));
    public static string BtnCancel => Get(nameof(BtnCancel));

    public static string FormatStatus(SubscribeJobState state) => state switch
    {
        SubscribeJobState.Pending => StatePending,
        SubscribeJobState.Subscribing => StateSubscribing,
        SubscribeJobState.Downloading => StateDownloading,
        SubscribeJobState.WaitingInstall => StateWaitingInstall,
        SubscribeJobState.Installed => StateInstalled,
        SubscribeJobState.Failed => StateFailed,
        SubscribeJobState.TimedOut => StateTimedOut,
        _ => "?",
    };
}
