using System;
using System.Collections.Generic;
using System.Linq;
using AutoModSubscriber.Disable;
using AutoModSubscriber.Protocol;
using Identity = AutoModSubscriber.Protocol.ModMismatchAnalysis.Identity;
using AutoModSubscriber.Subscribe;
using Godot;
using MegaCrit.Sts2.Core.Entities.Multiplayer;
using MegaCrit.Sts2.Core.Modding;

namespace AutoModSubscriber.UI;

/// <summary>Native controls for resolving a multiplayer mod mismatch. No changes until the player clicks.</summary>
public partial class AutoSubscribeDialog : Control
{
    private const float DefaultWidth = 1080;
    private const float DefaultHeight = 760;

    private readonly List<ModRow> _subscribeRows = new();
    private readonly List<DisableCheckboxRow> _disableRows = new();

    private readonly Dictionary<Identity, Button> _enableRows = [];
    private Button? _enableAll;
    private PanelContainer _panel = null!;
    private Label _hintLabel = null!;
    private Button _subscribeAllBtn = null!;
    private Button _disableSelectedBtn = null!;
    private Godot.Timer _pollTimer = null!;

    private bool _subscribeInProgress;
    private readonly HashSet<string> _knownIds = new(StringComparer.Ordinal);

    public static AutoSubscribeDialog Build(ConnectionFailureExtraInfo extra)
    {
        var dlg = new AutoSubscribeDialog
        {
            Name = "AutoSubscribeDialog",
            MouseFilter = MouseFilterEnum.Stop,
        };
        dlg.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        dlg.BuildTree(extra);
        return dlg;
    }

    private void BuildTree(ConnectionFailureExtraInfo extra)
    {
        var dim = new ColorRect
        {
            Color = new Color(0, 0, 0, 0.6f),
            MouseFilter = MouseFilterEnum.Stop,
        };
        dim.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(dim);

        // Use Godot's built-in controls and theme, independently of the game's artwork.
        Theme = DialogTheme.Create(DialogStrings.CurrentLanguage);
        LayoutDirection = DialogStrings.IsRightToLeft ? LayoutDirectionEnum.Rtl : LayoutDirectionEnum.Ltr;
        _panel = new PanelContainer { Name = "DialogPanel" };
        _panel.SetAnchorsAndOffsetsPreset(LayoutPreset.Center);
        _panel.AddThemeStyleboxOverride("panel", MakePanelStyle(new Color("20242c"), 28, 24));
        AddChild(_panel);
        var root = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ExpandFill };
        root.AddThemeConstantOverride("separation", 16);
        _panel.AddChild(root);
        var heading = new HBoxContainer();
        root.AddChild(heading);
        var title = new Label { Text = DialogStrings.Title, SizeFlagsHorizontal = SizeFlags.ExpandFill, AutowrapMode = TextServer.AutowrapMode.WordSmart };
        title.AddThemeFontSizeOverride("font_size", 32);
        heading.AddChild(title);
        var product = new Label { Name = "ProductName", Text = "AutoModSubscriber", TextDirection = TextDirection.Ltr, SizeFlagsVertical = SizeFlags.ShrinkCenter };
        product.AddThemeFontSizeOverride("font_size", 18);
        product.AddThemeColorOverride("font_color", new Color("a7b0bf"));
        heading.AddChild(product);
        var subtitle = new Label { Text = DialogStrings.Subtitle, AutowrapMode = TextServer.AutowrapMode.WordSmart };
        subtitle.AddThemeFontSizeOverride("font_size", 21);
        subtitle.AddThemeColorOverride("font_color", new Color("b8c0ce"));
        root.AddChild(subtitle);

        var missingOnLocal = Compat.GameApi.Missing(extra, true);
        var missingOnRemote = Compat.GameApi.Missing(extra, false);

        foreach (var id in ModWorkshopMap.Snapshot().Keys) _knownIds.Add(id);
        foreach (var mod in ModManager.Mods)
            if (!string.IsNullOrEmpty(mod.manifest?.id)) _knownIds.Add(mod.manifest.id);
        var plan = ModMismatchAnalysis.Analyze(missingOnLocal, missingOnRemote, _knownIds);
        GD.Print($"{ModuleInit.LogTag} Mismatch classified: missing={plan.Missing.Count}, extra={plan.Extra.Count}, versions={plan.VersionConflicts.Count}, unknown={plan.Unknown.Count}");

        var bodyScroll = new ScrollContainer
        {
            Name = "ModListScroll",
            FollowFocus = true,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill,
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
        };
        root.AddChild(bodyScroll);
        var body = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        body.AddThemeConstantOverride("separation", 14);
        bodyScroll.AddChild(body);
        BuildMissingOnLocalSection(body, plan);
        if (plan.Extra.Count > 0)
        {
            var extraSection = AddSection(body, DialogStrings.SectionMissingOnHost, plan.Extra.Count);
            foreach (var item in plan.Extra)
            {
                var row = DisableCheckboxRow.Build(item.Raw, item.Id);
                extraSection.AddChild(row);
                _disableRows.Add(row);
            }
        }
        if (plan.VersionConflicts.Count > 0)
        {
            var conflicts = AddSection(body, DialogStrings.SectionVersionConflict, plan.VersionConflicts.Count);
            foreach (var conflict in plan.VersionConflicts)
                conflicts.AddChild(new Label
                {
                    Name = $"VersionConflict_{conflict.Host.Id}",
                    Text = DialogStrings.Format(nameof(DialogStrings.VersionConflictLine), conflict.Host.Id, conflict.Host.Version, conflict.Local.Version),
                    AutowrapMode = TextServer.AutowrapMode.WordSmart,
                    SizeFlagsHorizontal = SizeFlags.ExpandFill,
                });
            var explanation = new Label { Text = DialogStrings.HintVersionConflict, AutowrapMode = TextServer.AutowrapMode.WordSmart };
            explanation.AddThemeFontSizeOverride("font_size", 20);
            explanation.AddThemeColorOverride("font_color", new Color("d9bf8c"));
            conflicts.AddChild(explanation);
        }
        if (plan.Unknown.Count > 0)
            body.AddChild(new Label { Text = DialogStrings.HintUnknownIdentity + " " + string.Join(", ", plan.Unknown.Select(x => x.Raw)), AutowrapMode = TextServer.AutowrapMode.WordSmart });
        root.AddChild(new HSeparator());
        _hintLabel = new Label { AutowrapMode = TextServer.AutowrapMode.WordSmart, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _hintLabel.AddThemeFontSizeOverride("font_size", 20);
        _hintLabel.AddThemeColorOverride("font_color", new Color("b8c0ce"));
        root.AddChild(_hintLabel);
        // Keep the main actions visible while the single middle list scrolls.
        var footer = new BoxContainer { Name = "DialogActions", SizeFlagsHorizontal = SizeFlags.ExpandFill };
        footer.AddThemeConstantOverride("separation", 12);
        _subscribeAllBtn = MakeAction(DialogStrings.BtnSubscribeAll, OnSubscribeAll);
        _disableSelectedBtn = MakeAction(DialogStrings.BtnDisableSelected, OnDisableSelected);
        _disableSelectedBtn.Visible = _disableRows.Count != 0;
        _subscribeAllBtn.Visible = _subscribeRows.Count != 0;
        footer.AddChild(_subscribeAllBtn);
        footer.AddChild(_disableSelectedBtn);
        footer.AddChild(new Control { Name = "ActionSpacer", SizeFlagsHorizontal = SizeFlags.ExpandFill });
        var closeBtn = MakeAction(DialogStrings.BtnClose, OnClose);
        closeBtn.Name = "CloseDialog";
        footer.AddChild(closeBtn);
        root.AddChild(footer);
        SetHint(InitialHint());

        _pollTimer = new Godot.Timer
        {
            WaitTime = 0.25f,
            Autostart = false,
            OneShot = false,
        };
        _pollTimer.Timeout += OnPoll;
        AddChild(_pollTimer);
        RefreshSubscribeRows();
        DialogTheme.ApplyTextDirection(this, DialogStrings.IsRightToLeft);
    }

    public override void _Ready()
    {
        Resized += UpdatePanelLayout;
        UpdatePanelLayout();
        _subscribeInProgress = HasActiveSubscriptions();
        RefreshSubscribeRows();
        if (_subscribeInProgress)
            _pollTimer.Start();
    }

    private void SetHint(string message)
    {
        _hintLabel.Text = message;
        _hintLabel.Visible = !string.IsNullOrEmpty(_hintLabel.Text);
    }

    private void UpdatePanelLayout()
    {
        float width = Math.Min(DefaultWidth, Math.Max(320, Size.X - 64));
        float height = Math.Min(DefaultHeight, Math.Max(240, Size.Y - 64));
        if (_panel.FindChild("ProductName", true, false) is Label product)
            product.Visible = width >= 800;
        if (_panel.FindChild("DialogActions", true, false) is BoxContainer actions)
        {
            float buttonsWidth = actions.GetChildren().OfType<Button>().Where(b => b.Visible).Sum(button => button.GetCombinedMinimumSize().X);
            actions.Vertical = width < 720 || buttonsWidth + 36 > width - 56;
            actions.GetNode<Control>("ActionSpacer").Visible = !actions.Vertical;
        }
        foreach (var row in _subscribeRows) row.SetAvailableWidth(Math.Max(160, width - 112));
        _panel.OffsetLeft = -width / 2;
        _panel.OffsetRight = width / 2;
        _panel.OffsetTop = -height / 2;
        _panel.OffsetBottom = height / 2;
    }

    private static StyleBoxFlat MakePanelStyle(Color background, int horizontal, int vertical) => new()
    {
        BgColor = background, BorderColor = new Color("414855"),
        BorderWidthLeft = 1, BorderWidthRight = 1, BorderWidthTop = 1, BorderWidthBottom = 1,
        CornerRadiusTopLeft = 8, CornerRadiusTopRight = 8, CornerRadiusBottomLeft = 8, CornerRadiusBottomRight = 8,
        ContentMarginLeft = horizontal, ContentMarginRight = horizontal,
        ContentMarginTop = vertical, ContentMarginBottom = vertical,
    };

    private static Button MakeAction(string text, Action pressed)
    {
        var button = new Button { Text = text, CustomMinimumSize = new Vector2(144, 48) };
        button.Pressed += pressed;
        return button;
    }

    private static VBoxContainer AddSection(VBoxContainer parent, string text, int count)
    {
        var card = new PanelContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        card.AddThemeStyleboxOverride("panel", MakePanelStyle(new Color("292e37"), 18, 14));
        parent.AddChild(card);
        var content = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        content.AddThemeConstantOverride("separation", 10);
        card.AddChild(content);
        var header = new HBoxContainer();
        content.AddChild(header);
        var title = new Label { Text = text, SizeFlagsHorizontal = SizeFlags.ExpandFill, AutowrapMode = TextServer.AutowrapMode.WordSmart };
        title.AddThemeColorOverride("font_color", new Color("dce5f3"));
        header.AddChild(title);
        var total = new Label { Name = "SectionCount", Text = count.ToString(), SizeFlagsVertical = SizeFlags.ShrinkCenter };
        total.AddThemeFontSizeOverride("font_size", 20);
        total.AddThemeColorOverride("font_color", new Color("9caabd"));
        header.AddChild(total);
        return content;
    }

    private void BuildMissingOnLocalSection(VBoxContainer body, ModMismatchAnalysis.Result plan)
    {
        var wanted = plan.Missing.DistinctBy(x => x.Id).ToDictionary(x => x.Id);
        var excluded = plan.VersionConflicts.Select(x => x.Host.Id).Concat(plan.Extra.Select(x => x.Id)).ToHashSet();
        foreach (var parent in plan.Missing)
        {
            if (!ModWorkshopMap.TryGetEntry(parent.Id, out var entry) || entry?.Dependencies == null) continue;
            foreach (var id in entry.Dependencies)
                if (!string.IsNullOrWhiteSpace(id) && !excluded.Contains(id))
                    wanted.TryAdd(id, new Identity(id, id, "", true));
        }

        var groups = wanted.Values.GroupBy(item => InstalledMods.Inspect(item, out _))
            .ToDictionary(group => group.Key, group => group.ToList());
        if (groups.TryGetValue(LocalModStatus.Disabled, out var disabled))
        {
            var section = AddSection(body, DialogStrings.SectionDisabled, disabled.Count);
            _enableAll = MakeAction(DialogStrings.BtnEnableAll, () => Enable(_enableRows.Keys.Where(x => !_enableRows[x].Disabled)));
            _enableAll.Name = "EnableAll";
            section.AddChild(_enableAll);
            foreach (var item in disabled)
            {
                var line = new HBoxContainer();
                section.AddChild(line);
                line.AddChild(new Label { Text = item.Raw, TextDirection = TextDirection.Ltr,
                    AutowrapMode = TextServer.AutowrapMode.WordSmart, SizeFlagsHorizontal = SizeFlags.ExpandFill });
                var enable = MakeAction(DialogStrings.BtnEnable, () => Enable([item]));
                enable.Name = $"Enable_{item.Id}";
                line.AddChild(enable);
                _enableRows.Add(item, enable);
            }
        }

        if (groups.TryGetValue(LocalModStatus.Missing, out var missing))
        {
            var section = AddSection(body, DialogStrings.SectionMissingOnLocal, missing.Count);
            foreach (var item in missing)
            {
                ModWorkshopMap.TryGet(item.Id, out var fileId);
                var row = ModRow.Build(item, fileId);
                row.OnSingleSubscribe = () => StartSubscriptions([row]);
                section.AddChild(row);
                _subscribeRows.Add(row);
            }
        }

        void Explain(LocalModStatus status, string heading, string hint)
        {
            if (!groups.TryGetValue(status, out var matches)) return;
            var section = AddSection(body, heading, matches.Count);
            foreach (var item in matches)
            {
                string text = item.Raw;
                if (status == LocalModStatus.VersionConflict)
                {
                    InstalledMods.Inspect(item, out var mod);
                    text = DialogStrings.Format(nameof(DialogStrings.VersionConflictLine), item.Id, item.Version, mod?.manifest?.version ?? "?");
                }
                section.AddChild(new Label { Name = $"{status}_{item.Id}", Text = text, AutowrapMode = TextServer.AutowrapMode.WordSmart });
            }
            section.AddChild(new Label { Text = hint, AutowrapMode = TextServer.AutowrapMode.WordSmart });
        }
        Explain(LocalModStatus.Failed, DialogStrings.SectionFailed, DialogStrings.HintFailed);
        Explain(LocalModStatus.VersionConflict, DialogStrings.SectionVersionConflict, DialogStrings.HintVersionConflict);
        Explain(LocalModStatus.Ambiguous, DialogStrings.StateNotVerified, DialogStrings.HintAmbiguous);
        Explain(LocalModStatus.Restart, DialogStrings.StateRestart, DialogStrings.HintRestart);
    }

    private void Enable(IEnumerable<Identity> items)
    {
        var result = InstalledMods.Enable(items.ToList());
        foreach (var (wanted, button) in _enableRows)
        {
            if (!result.Succeeded.Contains(wanted.Id)) continue;
            button.Disabled = true;
            button.Text = DialogStrings.StateRestart;
        }
        if (_enableAll != null) _enableAll.Disabled = _enableRows.Values.All(b => b.Disabled);
        SetHint(result.BackupFailed ? DialogStrings.HintBackupFailed
            : DialogStrings.Format(nameof(DialogStrings.HintEnabled), result.Succeeded.Count, result.Failed.Count));
    }

    private string InitialHint()
    {
        if (_subscribeRows.Count > 0)
        {
            if (!WorkshopSubscriber.Instance.IsSteamAvailable) return DialogStrings.HintSteamUnavailable;
            if (!ModWorkshopMap.HostHasMod) return DialogStrings.HintHostNotInstalled;
            if (_subscribeRows.All(row => row.FileId == 0)) return DialogStrings.HintHostHasModNoWorkshop;
        }
        return _subscribeRows.Count + _enableRows.Count + _disableRows.Count > 0 ? DialogStrings.HintBackup : "";
    }

    private void OnSubscribeAll()
    {
        if (!_subscribeInProgress) StartSubscriptions(_subscribeRows.Where(CanSubmit).ToList());
    }

    private void StartSubscriptions(List<ModRow> rows)
    {
        if (rows.Count == 0) return;
        if (!SubscriptionChecks.Start(GetTree(), rows.Select(r => (r.Wanted, r.FileId)).ToList()))
        {
            SetHint(DialogStrings.HintBackupFailed);
            return;
        }
        _subscribeInProgress = true;
        RefreshSubscribeRows();
        _pollTimer.Start();
    }

    private void OnPoll()
    {
        RefreshSubscribeRows();
        if (HasActiveSubscriptions()) return;
        _pollTimer.Stop();
        _subscribeInProgress = false;
        int succ = 0, fail = 0;
        foreach (var row in _subscribeRows)
        {
            if (SubscriptionChecks.Find(row.Wanted, row.FileId, out _, out var verified) == null) continue;
            if (verified) succ++;
            else fail++;
        }
        SetHint(DialogStrings.Format(nameof(DialogStrings.HintSubscribeDone), succ, fail));
        RefreshSubscribeRows();
    }

    private bool HasActiveSubscriptions() => _subscribeRows.Any(row =>
        SubscriptionChecks.Find(row.Wanted, row.FileId, out var pending, out _) != null && pending);

    private static bool CanSubmit(ModRow row) => row.FileId != 0
        && (SubscriptionChecks.Find(row.Wanted, row.FileId, out _, out _) is null
            or { State: SubscribeJobState.Failed or SubscribeJobState.TimedOut });

    private void RefreshSubscribeRows()
    {
        foreach (var row in _subscribeRows)
        {
            var job = SubscriptionChecks.Find(row.Wanted, row.FileId, out bool pending, out bool verified);
            row.Refresh(job, pending, verified);
        }
        var actionable = _subscribeRows.Where(CanSubmit).ToList();
        _subscribeAllBtn.Disabled = _subscribeInProgress
            || actionable.Count == 0 || !WorkshopSubscriber.Instance.IsSteamAvailable;
        _subscribeAllBtn.Text = actionable.Count > 0
            && actionable.All(row => SubscriptionChecks.Find(row.Wanted, row.FileId, out _, out _) != null)
                ? DialogStrings.BtnRetry : DialogStrings.BtnSubscribeAll;
    }

    private void OnDisableSelected()
    {
        var ids = _disableRows.Where(r => r.IsChecked).Select(r => r.ManifestId).ToList();
        if (ids.Count == 0) return;

        _disableSelectedBtn.Disabled = true;

        var result = ModDisableApplier.Apply(ids);
        string append = DialogStrings.Format(nameof(DialogStrings.HintDisableDone),
            result.Succeeded.Count, result.Failed.Count);
        if (result.PersistenceUncertain) append += "\n" + DialogStrings.HintDisablePersistenceUncertain;

        SetHint(result.BackupFailed ? DialogStrings.HintBackupFailed : append);
        _disableSelectedBtn.Disabled = result.Failed.Count == 0;
    }

    private void OnClose()
    {
        QueueFree();
    }
}
