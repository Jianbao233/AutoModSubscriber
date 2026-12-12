using System.Reflection;
using MegaCrit.Sts2.Core.Entities.Multiplayer;
using MegaCrit.Sts2.Core.Modding;
using Steamworks;

namespace AutoModSubscriber.Compat;

/// <summary>Resolve only the members that changed between game releases, in the already loaded game assembly.</summary>
internal static class GameApi
{
    private static readonly Assembly Game = typeof(ModManager).Assembly;
    private static readonly Type? Peer = Game.GetType("MegaCrit.Sts2.Core.Multiplayer.PeerVersionInfo");
    private static readonly Type Message = Peer ?? Game.GetType("MegaCrit.Sts2.Core.Multiplayer.Messages.Lobby.InitialGameInfoMessage", true)!;
    private static readonly Type Reader = Peer == null ? Message : Game.GetType("MegaCrit.Sts2.Core.Multiplayer.Connection.HandshakeManager", true)!;
    private static readonly FieldInfo? ItemId = typeof(Mod).GetField("workshopId");
    private static readonly FieldInfo? Mods = Message.GetField("otherMods");

    internal static bool Modern => Peer != null;
    internal static MethodInfo HostMethod => Message.GetMethod(Modern ? "LocalDefault" : "Basic")
        ?? throw new MissingMethodException(Message.Name, "version factory");
    internal static MethodInfo ClientMethod => Reader.GetMethod(Modern ? "TryReadHandshakeMessage" : "Deserialize",
        BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance)
        ?? throw new MissingMethodException(Reader.Name, "version reader");

    internal static object? ReadRemote(object handshake) => handshake.GetType().GetField("remoteVersionInfo")?.GetValue(handshake);
    internal static List<string>? OtherMods(object? message) => message == null ? null : Mods?.GetValue(message) as List<string>;
    internal static ulong? WorkshopId(Mod mod) => ItemId?.GetValue(mod) as ulong?;
    internal static List<string>? Missing(ConnectionFailureExtraInfo extra, bool local)
    {
        var type = typeof(ConnectionFailureExtraInfo);
        var getter = type.GetMethod(local ? "GetMissingModsOnLocal" : "GetMissingModsOnRemote", [typeof(bool)]);
        if (getter != null) return (List<string>?)getter.Invoke(extra, [false]);
        return type.GetField(local ? "missingModsOnLocal" : "missingModsOnHost")?.GetValue(extra) as List<string>;
    }

    internal static void OpenWorkshop(string url)
    {
        var open = Game.GetType("MegaCrit.Sts2.Core.Modding.ModHelper")?.GetMethod("OpenLink", [typeof(string)]);
        if (open != null) open.Invoke(null, [url]);
        else if (Subscribe.WorkshopSubscriber.Instance.IsSteamAvailable) SteamFriends.ActivateGameOverlayToWebPage(url);
        else Godot.DisplayServer.ClipboardSet(url);
    }
}
