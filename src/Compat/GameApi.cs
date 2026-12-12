using System.Reflection;
using MegaCrit.Sts2.Core.Entities.Multiplayer;
using MegaCrit.Sts2.Core.Modding;
using Steamworks;

namespace AutoModSubscriber.Compat;

/// <summary>Resolve only the members that changed between game releases, in the already loaded game assembly.</summary>
internal static class GameApi
{
    private static readonly Assembly Game = typeof(ModManager).Assembly;
    private static readonly FieldInfo? ItemId = typeof(Mod).GetField("workshopId");

    // Keep handshake discovery independent of settings, Workshop IDs and failure dialogs.
    private static class Network
    {
        internal static readonly HandshakeApi Api = new(
            Game.GetType("MegaCrit.Sts2.Core.Multiplayer.Messages.Lobby.InitialGameInfoMessage"),
            Game.GetType("MegaCrit.Sts2.Core.Multiplayer.PeerVersionInfo"),
            Game.GetType("MegaCrit.Sts2.Core.Multiplayer.Connection.HandshakeManager"));
    }

    internal static HandshakeApi Handshake => Network.Api;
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
