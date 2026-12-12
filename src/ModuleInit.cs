using System;
using Godot;
using HarmonyLib;
using AutoModSubscriber.Protocol;
using AutoModSubscriber.UI;

namespace AutoModSubscriber;

[MegaCrit.Sts2.Core.Modding.ModInitializer(nameof(Initialize))]
public static class ModuleInit
{
    public const string ModId = "AutoModSubscriber";
    public const string LogTag = "[AutoModSubscriber]";

    private static bool _initialized;

    public static void Initialize()
    {
        if (_initialized) return;
        _initialized = true;

        try
        {
            GD.Print($"{LogTag} ModuleInit.Initialize() called");
            GD.Print($"{LogTag} {typeof(ModuleInit).Assembly.GetName().Version} single DLL");

            var harmony = new Harmony($"jianbao.{ModId}");
            var patchTypes = new[]
            {
                typeof(HostInitialInfoSidecarPatch),
                typeof(ClientInitialInfoSidecarPatch),
                typeof(ClientModMismatchInterceptPatch),
                typeof(RestoreSettingsPatch)
            };

            int hookCount = 0;
            foreach (var patchType in patchTypes)
            {
                try
                {
                    if (patchType == typeof(HostInitialInfoSidecarPatch))
                    {
                        HostInitialInfoSidecarPatch.Install(harmony);
                        var api = Compat.GameApi.Handshake;
                        GD.Print($"{LogTag} Protocol {api.Mode}: {api.HostMethod.Name} / {api.ClientMethod.Name}");
                    }
                    else if (patchType == typeof(ClientInitialInfoSidecarPatch)) ClientInitialInfoSidecarPatch.Install(harmony);
                    else harmony.CreateClassProcessor(patchType).Patch();
                    hookCount++;
                }
                catch (Exception ex)
                {
                    GD.PrintErr($"{LogTag} Failed to apply {patchType.Name}: {ex}");
                }
            }

            GD.Print($"{LogTag} Harmony initialization complete: {hookCount}/{patchTypes.Length} patch class(es) applied");
        }
        catch (Exception ex)
        {
            GD.PrintErr($"{LogTag} ModuleInit failed: {ex}");
        }
    }
}
