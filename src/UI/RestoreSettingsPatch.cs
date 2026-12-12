using AutoModSubscriber.Disable;
using AutoModSubscriber.Subscribe;
using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Nodes.CommonUi;
using MegaCrit.Sts2.Core.Nodes.Screens.ModdingScreen;

namespace AutoModSubscriber.UI;

[HarmonyPatch(typeof(NModdingScreen), nameof(NModdingScreen._Ready))]
internal static class RestoreSettingsPatch
{
    [HarmonyPostfix]
    private static void Postfix(NModdingScreen __instance)
    {
        var screen = __instance;
        var button = new Button
        {
            Name = "AMSRestore", Text = DialogStrings.BtnRestore, TooltipText = DialogStrings.HintRestoreConfirm,
            Theme = DialogTheme.Create(DialogStrings.CurrentLanguage), ClipText = true,
            AnchorLeft = 0.55f, AnchorRight = 0.85f, OffsetTop = 18, OffsetBottom = 70,
        };
        screen.AddChild(button);
        button.Pressed += () => ShowConfirmation(screen, button);
        screen.VisibilityChanged += () =>
        {
            if (screen.IsVisibleInTree()) Refresh(screen, button);
            else screen.GetNodeOrNull<Control>("AMSConfirmOverlay")?.QueueFree();
        };
        Refresh(screen, button);
    }

    private static void Refresh(NModdingScreen screen, Button button)
    {
        button.Visible = ModBackup.Available();
        foreach (var row in screen.FindChildren("*", "Control", true, false).OfType<NModMenuRow>())
            if (row.Mod != null && row.GetNodeOrNull<NTickbox>("Tickbox") is { } tick)
                tick.IsTicked = !ModDisableApplier.Settings.IsModDisabled(row.Mod);
        screen.OnModEnabledOrDisabled();
    }

    private static void ShowConfirmation(NModdingScreen screen, Button restore)
    {
        if (screen.HasNode("AMSConfirmOverlay")) return;
        var overlay = new ColorRect
        {
            Name = "AMSConfirmOverlay", Color = new Color(0, 0, 0, 0.82f),
            Theme = restore.Theme, MouseFilter = Control.MouseFilterEnum.Stop,
            LayoutDirection = DialogStrings.IsRightToLeft ? Control.LayoutDirectionEnum.Rtl : Control.LayoutDirectionEnum.Ltr
        };
        screen.AddChild(overlay);
        overlay.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        var panel = new VBoxContainer { AnchorLeft = 0.24f, AnchorRight = 0.76f, AnchorTop = 0.38f, AnchorBottom = 0.62f };
        panel.AddThemeConstantOverride("separation", 18);
        overlay.AddChild(panel);
        var label = new Label { Name = "AMSRestoreMessage", Text = DialogStrings.HintRestoreConfirm,
            AutowrapMode = TextServer.AutowrapMode.WordSmart, HorizontalAlignment = HorizontalAlignment.Center };
        panel.AddChild(label);
        var confirm = new Button { Name = "AMSConfirmRestore", Text = DialogStrings.BtnConfirmRestore };
        var cancel = new Button { Name = "AMSCancelRestore", Text = DialogStrings.BtnCancel };
        panel.AddChild(confirm);
        panel.AddChild(cancel);
        cancel.Pressed += () => overlay.QueueFree();
        confirm.Pressed += () =>
        {
            if (SubscriptionChecks.Busy) { label.Text = DialogStrings.HintRestoreBusy; return; }
            if (!ModBackup.Restore()) { label.Text = DialogStrings.HintRestoreFailed; return; }
            SubscriptionChecks.ClearFinished();
            label.Text = DialogStrings.HintRestoreDone;
            confirm.Visible = false;
            cancel.Text = DialogStrings.BtnClose;
            Refresh(screen, restore);
            cancel.GrabFocus();
        };
        DialogTheme.ApplyTextDirection(overlay, DialogStrings.IsRightToLeft);
        cancel.GrabFocus();
    }
}
