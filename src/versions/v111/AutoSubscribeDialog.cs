using System;
using System.Collections.Generic;
using System.Linq;
using AutoModSubscriber.Disable;
using AutoModSubscriber.Protocol;
using AutoModSubscriber.Subscribe;
using Godot;
using MegaCrit.Sts2.Core.Entities.Multiplayer;
using MegaCrit.Sts2.Core.Modding;

namespace AutoModSubscriber.UI;

/// <summary>
/// Mod 不一致弹窗。挂到 SceneTree.Root，模态阻塞背后输入。
///
/// 双区块：
///   1. missingOnLocal -&gt; 自动订阅
///   2. missingOnHost  -&gt; 勾选禁用
///
/// 不调用 OS.Execute 也不退游戏；所有"完成"提示都是文案追加。
/// </summary>
public partial class AutoSubscribeDialog : Control
{
    private const float DefaultWidth = 1080;
    private const float DefaultHeight = 760;

    private readonly List<ModRow> _subscribeRows = new();
    private readonly List<DisableCheckboxRow> _disableRows = new();

    private PanelContainer _panel = null!;
    private Label _hintLabel = null!;
    private Button _subscribeAllBtn = null!;
    private Button _disableSelectedBtn = null!;
    private Godot.Timer _pollTimer = null!;

    private bool _subscribeInProgress;
    private readonly HashSet<string> _knownIds = new(StringComparer.Ordinal);
    private string _persistentHint = "";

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

        var missingOnLocal = extra.GetMissingModsOnLocal(nonGameplay: false);
        var missingOnRemote = extra.GetMissingModsOnRemote(nonGameplay: false);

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
        var missingSection = AddSection(body, DialogStrings.SectionMissingOnLocal, plan.Missing.Count);
        BuildMissingOnLocalSection(missingSection, plan.Missing.Select(x => x.Raw).ToList());
        if (missingSection.FindChild("SectionCount", true, false) is Label missingCount)
            missingCount.Text = _subscribeRows.Count.ToString();
        var extraSection = AddSection(body, DialogStrings.SectionMissingOnHost, plan.Extra.Count);
        BuildMissingOnHostSection(extraSection, plan.Extra.Select(x => x.Raw).ToList());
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
        body.AddChild(_hintLabel);
        // Keep the main actions visible while the single middle list scrolls.
        var footer = new BoxContainer { Name = "DialogActions", SizeFlagsHorizontal = SizeFlags.ExpandFill };
        footer.AddThemeConstantOverride("separation", 12);
        _subscribeAllBtn = MakeAction(DialogStrings.BtnSubscribeAll, OnSubscribeAll);
        _disableSelectedBtn = MakeAction(DialogStrings.BtnDisableSelected, OnDisableSelected);
        _disableSelectedBtn.Disabled = _disableRows.Count == 0;
        footer.AddChild(_subscribeAllBtn);
        footer.AddChild(_disableSelectedBtn);
        footer.AddChild(new Control { Name = "ActionSpacer", SizeFlagsHorizontal = SizeFlags.ExpandFill });
        var closeBtn = MakeAction(DialogStrings.BtnClose, OnClose);
        closeBtn.Name = "CloseDialog";
        footer.AddChild(closeBtn);
        root.AddChild(footer);
        UpdateInitialHint(plan.Missing.Select(x => x.Raw).ToList());
        SetHint(_hintLabel.Text);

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
        _hintLabel.Text = string.Join("\n", new[] { message, _persistentHint }.Where(x => !string.IsNullOrEmpty(x)).Distinct());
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
            float buttonsWidth = actions.GetChildren().OfType<Button>().Sum(button => button.GetCombinedMinimumSize().X);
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

    private void BuildMissingOnLocalSection(VBoxContainer root, List<string>? missing)
    {
        var vbox = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        vbox.AddThemeConstantOverride("separation", 8);
        root.AddChild(vbox);

        // 收集客机已加载的 mod id 集合
        var localLoadedIds = new HashSet<string>();
        try
        {
            foreach (var mod in MegaCrit.Sts2.Core.Modding.ModManager.Mods)
            {
                var mid = mod.manifest?.id;
                if (mod.state == ModLoadState.Loaded && !string.IsNullOrEmpty(mid)) localLoadedIds.Add(mid!);
            }
        }
        catch { /* ignore */ }

        var addedIds = new HashSet<string>();

        if (missing != null && missing.Count > 0)
        {
            foreach (var name in missing)
            {
                ParseIdVersion(name, out var id, out _);
                if (!addedIds.Add(id)) continue;
                ModWorkshopMap.TryGet(id, out var fileId);
                var row = ModRow.Build(name, id, fileId);
                row.OnSingleSubscribe = OnSingleSubscribeRequested;
                vbox.AddChild(row);
                _subscribeRows.Add(row);

                // 检查这个 mod 的 dependencies（前置），如果客机没装且在 sidecar 里有 fileId，追加一行
                if (ModWorkshopMap.TryGetEntry(id, out var entry) && entry != null && entry.Dependencies != null)
                {
                    foreach (var depId in entry.Dependencies)
                    {
                        if (addedIds.Contains(depId)) continue;
                        if (localLoadedIds.Contains(depId)) continue;

                        ModWorkshopMap.TryGet(depId, out var depFileId);
                        var depRow = ModRow.Build(depId, depId, depFileId);
                        depRow.OnSingleSubscribe = OnSingleSubscribeRequested;
                        vbox.AddChild(depRow);
                        _subscribeRows.Add(depRow);
                        addedIds.Add(depId);
                    }
                }
            }
        }
        else
        {
            vbox.AddChild(new Label { Text = DialogStrings.EmptySection });
        }

    }

    private void BuildMissingOnHostSection(VBoxContainer root, List<string>? missing)
    {
        var vbox = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        vbox.AddThemeConstantOverride("separation", 8);
        root.AddChild(vbox);

        if (missing == null || missing.Count == 0)
        {
            vbox.AddChild(new Label { Text = DialogStrings.EmptySection });
        }
        else
        {
            foreach (var name in missing)
            {
                ParseIdVersion(name, out var id, out _);
                var row = DisableCheckboxRow.Build(name, id);
                vbox.AddChild(row);
                _disableRows.Add(row);
            }
        }

    }

    private void UpdateInitialHint(IReadOnlyCollection<string> missingOnLocal)
    {
        if (!WorkshopSubscriber.Instance.IsSteamAvailable)
        {
            _hintLabel.Text = DialogStrings.HintSteamUnavailable;
            if (_subscribeAllBtn != null) _subscribeAllBtn.Disabled = true;
            return;
        }

        if (missingOnLocal.Count == 0)
        {
            _hintLabel.Text = "";
            return;
        }

        if (!ModWorkshopMap.HostHasMod)
        {
            _hintLabel.Text = DialogStrings.HintHostNotInstalled;
            return;
        }

        // host 装了本 mod。看缺失项里有几个能解析出 fileId
        int resolvable = 0;
        foreach (var raw in missingOnLocal)
        {
            ParseIdVersion(raw, out var id, out _);
            if (ModWorkshopMap.TryGet(id, out var fid) && fid != 0)
                resolvable++;
        }

        if (resolvable == 0)
        {
            _hintLabel.Text = DialogStrings.HintHostHasModNoWorkshop;
        }
        else
        {
            _hintLabel.Text = "";
        }
    }

    private void OnSubscribeAll()
    {
        if (_subscribeInProgress) return;

        var items = _subscribeRows
            .Where(CanSubmit)
            .Select(r => (r.ManifestId, r.FileId))
            .ToList();

        if (items.Count == 0) return;

        _subscribeInProgress = true;
        _subscribeAllBtn.Disabled = true;

        WorkshopSubscriber.Instance.Submit(items);
        RefreshSubscribeRows();
        _pollTimer.Start();
    }

    private void OnSingleSubscribeRequested()
    {
        _subscribeInProgress = true;
        RefreshSubscribeRows();
        _pollTimer.Start();
    }

    private void OnSubscribeFinished()
    {
        if (HasActiveSubscriptions()) return;
        _pollTimer.Stop();
        _subscribeInProgress = false;
        RefreshSubscribeRows();

        int succ = 0, fail = 0;
        foreach (var row in _subscribeRows)
        {
            var job = WorkshopSubscriber.Instance.Get(row.FileId);
            if (job == null) continue;
            if (job.State == SubscribeJobState.Installed) succ++;
            else if (job.IsTerminal) fail++;
        }
        SetHint(DialogStrings.Format(nameof(DialogStrings.HintSubscribeDone), succ, fail));
    }

    private void OnPoll()
    {
        try { WorkshopSubscriber.Instance.Poll(); }
        catch (Exception ex) { GD.PrintErr($"{ModuleInit.LogTag} Poll error: {ex}"); }

        RefreshSubscribeRows();
        // Always inspect the current jobs: a failed row may have been retried while
        // another job from the original batch was still running.
        if (_subscribeInProgress && !HasActiveSubscriptions())
            OnSubscribeFinished();
    }

    private bool HasActiveSubscriptions() => _subscribeRows.Any(row =>
        row.FileId != 0 && WorkshopSubscriber.Instance.Get(row.FileId) is { IsTerminal: false });

    private static bool CanSubmit(ModRow row) => row.FileId != 0
        && (WorkshopSubscriber.Instance.Get(row.FileId) is null
            or { State: SubscribeJobState.Failed or SubscribeJobState.TimedOut });

    private void RefreshSubscribeRows()
    {
        foreach (var row in _subscribeRows)
        {
            var job = row.FileId == 0 ? null : WorkshopSubscriber.Instance.Get(row.FileId);
            row.Refresh(job);
        }
        var actionable = _subscribeRows.Where(CanSubmit).ToList();
        _subscribeAllBtn.Disabled = _subscribeInProgress
            || !WorkshopSubscriber.Instance.IsSteamAvailable || actionable.Count == 0;
        _subscribeAllBtn.Text = actionable.Count > 0
            && actionable.All(row => WorkshopSubscriber.Instance.Get(row.FileId) != null)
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

        SetHint(append);
        _disableSelectedBtn.Disabled = result.Failed.Count == 0;
    }

    private void OnClose()
    {
        QueueFree();
    }

    private void ParseIdVersion(string raw, out string id, out string version)
    {
        var parsed = ModMismatchAnalysis.Parse(raw, _knownIds);
        id = parsed.Id;
        version = parsed.Version;
    }
}
