// Deliberately small substitutes: these tests never load Godot or call Steam.
namespace Godot
{
    public static class OS
    {
        public static string Locale { get; set; } = "en-US";
        public static bool ThrowOnGetLocale { get; set; }
        public static int GetLocaleCalls { get; private set; }
        public static string GetLocale()
        {
            GetLocaleCalls++;
            if (ThrowOnGetLocale) throw new InvalidOperationException("OS locale unavailable");
            return Locale;
        }
        public static void Reset()
        {
            Locale = "en-US";
            ThrowOnGetLocale = false;
            GetLocaleCalls = 0;
        }
    }

    public static class GD
    {
        public static void Print(string message) { }
        public static void PrintErr(string message) { }
    }
}

namespace MegaCrit.Sts2.Core.Localization
{
    public sealed class LocManager
    {
        private static LocManager? _instance = new();
        public static bool ThrowOnInstanceGet { get; set; }
        public static LocManager? Instance
        {
            get
            {
                if (ThrowOnInstanceGet) throw new InvalidOperationException("Localization not initialized");
                return _instance;
            }
            set => _instance = value;
        }
        public string? Language { get; set; }
        public static void Reset()
        {
            _instance = new();
            ThrowOnInstanceGet = false;
        }
    }
}

namespace AutoModSubscriber
{
    internal static class ModuleInit
    {
        internal const string ModId = "AutoModSubscriber";
        internal const string LogTag = "[AMS/OfflineTests]";
    }
}

namespace MegaCrit.Sts2.Core.Platform.Steam
{
    public static class SteamInitializer
    {
        public static bool Initialized { get; set; } = true;
    }
}

namespace Steamworks
{
    public readonly record struct PublishedFileId_t(ulong m_PublishedFileId);
    public readonly record struct SteamAPICall_t(ulong Value);
    public enum EResult { k_EResultOK = 1, k_EResultFail = 2, k_EResultAccessDenied = 15 }
    [Flags]
    public enum EItemState : uint
    {
        k_EItemStateNone = 0, k_EItemStateSubscribed = 1, k_EItemStateInstalled = 4,
        k_EItemStateNeedsUpdate = 8, k_EItemStateDownloading = 16, k_EItemStateDownloadPending = 32
    }
    public struct ItemInstalled_t { public PublishedFileId_t m_nPublishedFileId; }
    public struct DownloadItemResult_t
    {
        public PublishedFileId_t m_nPublishedFileId;
        public EResult m_eResult;
    }
    public struct RemoteStorageSubscribePublishedFileResult_t
    {
        public PublishedFileId_t m_nPublishedFileId;
        public EResult m_eResult;
    }

    public static class SteamAPI
    {
        public static bool Running { get; set; } = true;
        public static bool IsSteamRunning() => Running;
    }

    public sealed class Callback<T> : IDisposable where T : struct
    {
        private readonly Action<T> _handler;
        private bool _disposed;
        public static List<Callback<T>> Instances { get; } = new();
        private Callback(Action<T> handler) { _handler = handler; Instances.Add(this); }
        public static Callback<T> Create(Action<T> handler) => new(handler);
        public static void Emit(T reply)
        {
            foreach (var callback in Instances.ToArray())
                if (!callback._disposed) callback._handler(reply);
        }
        public static void Reset() { foreach (var instance in Instances) instance.Dispose(); Instances.Clear(); }
        public void Dispose() => _disposed = true;
    }

    public sealed class CallResult<T> : IDisposable where T : struct
    {
        private readonly Action<T, bool> _handler;
        public static List<CallResult<T>> Instances { get; } = new();
        public bool IsDisposed { get; private set; }
        public SteamAPICall_t Handle { get; private set; }
        private CallResult(Action<T, bool> handler) { _handler = handler; Instances.Add(this); }
        public static CallResult<T> Create(Action<T, bool> handler) => new(handler);
        public void Set(SteamAPICall_t handle) => Handle = handle;
        // forceQueued models a native callback already queued when disposal occurred.
        public void Deliver(T reply, bool ioFailure = false, bool forceQueued = false)
        {
            if (!IsDisposed || forceQueued) _handler(reply, ioFailure);
        }
        public static void Reset() { foreach (var instance in Instances) instance.Dispose(); Instances.Clear(); }
        public void Dispose() => IsDisposed = true;
    }

    public static class SteamUGC
    {
        public static Dictionary<ulong, EItemState> States { get; } = new();
        public static Dictionary<ulong, (ulong Done, ulong Total)> Progress { get; } = new();
        public static List<ulong> SubscribeRequests { get; } = new();
        public static List<ulong> DownloadRequests { get; } = new();
        private static ulong _nextCall;
        public static uint GetItemState(PublishedFileId_t file) => (uint)States.GetValueOrDefault(file.m_PublishedFileId);
        public static SteamAPICall_t SubscribeItem(PublishedFileId_t file)
        {
            SubscribeRequests.Add(file.m_PublishedFileId);
            return new(++_nextCall);
        }
        public static bool DownloadItem(PublishedFileId_t file, bool bHighPriority)
        {
            DownloadRequests.Add(file.m_PublishedFileId);
            return true;
        }
        public static bool GetItemDownloadInfo(PublishedFileId_t file, out ulong done, out ulong total)
        {
            var found = Progress.TryGetValue(file.m_PublishedFileId, out var progress);
            (done, total) = progress;
            return found;
        }
        public static void Reset()
        {
            States.Clear(); Progress.Clear(); SubscribeRequests.Clear(); DownloadRequests.Clear(); _nextCall = 0;
            SteamAPI.Running = true;
            MegaCrit.Sts2.Core.Platform.Steam.SteamInitializer.Initialized = true;
            Callback<ItemInstalled_t>.Reset(); Callback<DownloadItemResult_t>.Reset();
            CallResult<RemoteStorageSubscribePublishedFileResult_t>.Reset();
        }
    }
}
