using System;
using System.Collections.Generic;
using Godot;
using HarmonyLib;
using AutoModSubscriber.Compat;

namespace AutoModSubscriber.Protocol;

internal static class ClientInitialInfoSidecarPatch
{
    internal static void Install(Harmony harmony)
    {
        var api = GameApi.Handshake;
        var patch = api.Mode == HandshakeApi.Format.Dedicated ? nameof(AfterHandshake) : nameof(AfterDeserialize);
        harmony.Patch(api.ClientMethod, postfix: new HarmonyMethod(typeof(ClientInitialInfoSidecarPatch), patch));
    }

    private static void AfterHandshake(object __result) => Receive(__result);
    private static void AfterDeserialize(object __instance) => Receive(__instance);

    private static void Receive(object message)
    {
        try
        {
            var outcome = ProcessOtherMods(GameApi.Handshake.RemoteMods(message));
            switch (outcome)
            {
                case SidecarReceiveOutcome.Parsed:
                    GD.Print($"{ModuleInit.LogTag} Client parsed sidecar: hostHas={ModWorkshopMap.HostHasMod}, {ModWorkshopMap.Count} mapping(s)");
                    break;
                case SidecarReceiveOutcome.Invalid:
                    GD.Print($"{ModuleInit.LogTag} Client received invalid sidecar; workshop mapping cleared");
                    break;
                default:
                    GD.Print($"{ModuleInit.LogTag} Client received no sidecar; workshop mapping cleared");
                    break;
            }
        }
        catch (Exception ex)
        {
            ModWorkshopMap.Clear();
            GD.PrintErr($"{ModuleInit.LogTag} ClientInitialInfoSidecarPatch failed: {ex}");
        }
    }

    internal static SidecarReceiveOutcome ProcessOtherMods(List<string>? list)
    {
        // 握手是每次加入房间的状态边界；绝不能复用前一房间的映射。
        ModWorkshopMap.Clear();

        if (list == null || list.Count == 0)
            return SidecarReceiveOutcome.Missing;

        Dictionary<string, (ulong FileId, List<string> Deps)>? parsed = null;
        bool hostHas = false;
        bool sawSidecar = false;
        for (int i = list.Count - 1; i >= 0; i--)
        {
            string entry = list[i];
            if (!SidecarCodec.IsSidecarEntry(entry)) continue;

            sawSidecar = true;
            if (SidecarCodec.TryDecodeWithDeps(entry, out var map, out var sentinel))
            {
                parsed = map;
                hostHas = sentinel;
            }
            list.RemoveAt(i);
        }

        if (parsed == null)
            return sawSidecar ? SidecarReceiveOutcome.Invalid : SidecarReceiveOutcome.Missing;

        var entries = new Dictionary<string, ModWorkshopMap.ModEntry>(parsed.Count);
        foreach (var kv in parsed)
            entries[kv.Key] = new ModWorkshopMap.ModEntry { FileId = kv.Value.FileId, Dependencies = kv.Value.Deps };
        ModWorkshopMap.Replace(entries, hostHas);
        return SidecarReceiveOutcome.Parsed;
    }
}

internal enum SidecarReceiveOutcome
{
    Missing,
    Invalid,
    Parsed
}
