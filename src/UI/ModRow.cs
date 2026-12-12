using System;
using AutoModSubscriber.Subscribe;
using Godot;

namespace AutoModSubscriber.UI;

/// <summary>
/// 区块 1 的单行：mod 名字 + 状态文字 + 进度条 + 订阅按钮 + 打开工坊按钮。
/// </summary>
public partial class ModRow : BoxContainer
{
    public string ManifestId { get; private set; } = "";
    public ulong FileId { get; private set; }

    /// <summary>
    /// 当用户点"订阅"按钮时触发，由 Dialog 挂载。
    /// </summary>
    public Action? OnSingleSubscribe;

    private HFlowContainer _actions = null!;
    private float _availableWidth;
    private Label _name = null!;
    private Label _status = null!;
    private ProgressBar _bar = null!;
    private Button _subscribeBtn = null!;
    private Button _openBtn = null!;

    public static ModRow Build(string displayName, string manifestId, ulong fileId)
    {
        var row = new ModRow
        {
            Name = $"Row_{manifestId}",
            ManifestId = manifestId,
            FileId = fileId,
        };
        row.CustomMinimumSize = new Vector2(0, 48);

        row.AddThemeConstantOverride("separation", 14);
        var identity = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        row.AddChild(identity);
        row._name = new Label
        {
            Text = displayName,
            TextDirection = TextDirection.Ltr,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            ClipText = true,
            TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis,
            TooltipText = displayName,
        };
        identity.AddChild(row._name);

        row._bar = new ProgressBar
        {
            CustomMinimumSize = new Vector2(0, 6),
            MaxValue = 100,
            ShowPercentage = false,
            SizeFlagsVertical = SizeFlags.ShrinkCenter,
        };
        row._bar.Visible = false;
        identity.AddChild(row._bar);

        row._actions = new HFlowContainer { Alignment = FlowContainer.AlignmentMode.End };
        row._actions.AddThemeConstantOverride("h_separation", 14);
        row._actions.AddThemeConstantOverride("v_separation", 8);
        row.AddChild(row._actions);

        row._status = new Label
        {
            CustomMinimumSize = new Vector2(130, 0),
            HorizontalAlignment = HorizontalAlignment.Right,
        };
        row._status.AddThemeFontSizeOverride("font_size", 21);
        row._actions.AddChild(row._status);

        row._subscribeBtn = new Button
        {
            Text = DialogStrings.BtnSubscribeOne,
            CustomMinimumSize = new Vector2(108, 44),
            Visible = false,
        };
        row._subscribeBtn.Pressed += row.OnSubscribePressed;
        row._actions.AddChild(row._subscribeBtn);

        row._openBtn = new Button
        {
            Text = DialogStrings.BtnOpenWorkshop,
            CustomMinimumSize = new Vector2(144, 44),
        };
        row._openBtn.Pressed += row.OnOpenWorkshopPressed;
        row._actions.AddChild(row._openBtn);

        row.SetStatus(SubscribeJobState.Pending, 0, 0, fileId == 0);
        return row;
    }

    public void Refresh(SubscribeJob? job)
    {
        if (job == null)
        {
            SetStatus(SubscribeJobState.Pending, 0, 0, FileId == 0);
            return;
        }
        SetStatus(job.State, job.BytesDownloaded, job.BytesTotal, false);
    }

    private void SetStatus(SubscribeJobState state, ulong done, ulong total, bool noWorkshopId)
    {
        if (noWorkshopId)
        {
            _status.Text = DialogStrings.StateNoWorkshopId;
            _bar.Visible = false;
            _subscribeBtn.Visible = false;
            UpdateActionLayout();
            return;
        }

        _status.Text = DialogStrings.FormatStatus(state);
        _status.AddThemeColorOverride("font_color", state switch
        {
            SubscribeJobState.Installed => new Color("9ed6b4"),
            SubscribeJobState.Failed or SubscribeJobState.TimedOut => new Color("f2a8a8"),
            _ => new Color("c4cbd7"),
        });

        bool showBar = state == SubscribeJobState.Downloading
                    || state == SubscribeJobState.WaitingInstall;
        _bar.Visible = showBar;
        if (showBar)
        {
            _bar.MaxValue = total > 0 ? total : 100;
            _bar.Value = total > 0 ? Math.Min(done, total) : 0;
        }
        else if (state == SubscribeJobState.Installed)
        {
            _bar.Visible = true;
            _bar.MaxValue = 100;
            _bar.Value = 100;
        }

        bool retry = state is SubscribeJobState.Failed or SubscribeJobState.TimedOut;
        _subscribeBtn.Text = retry ? DialogStrings.BtnRetry : DialogStrings.BtnSubscribeOne;
        _subscribeBtn.Visible = state == SubscribeJobState.Pending || retry;
        _subscribeBtn.Disabled = !WorkshopSubscriber.Instance.IsSteamAvailable;
        UpdateActionLayout();
    }

    public void SetAvailableWidth(float width)
    {
        _availableWidth = width;
        UpdateActionLayout();
    }

    private void UpdateActionLayout()
    {
        if (_actions == null || _availableWidth <= 0) return;
        float actionWidth = 0;
        int count = 0;
        foreach (Control child in _actions.GetChildren())
            if (child.Visible) { actionWidth += child.GetCombinedMinimumSize().X; count++; }
        actionWidth += Math.Max(0, count - 1) * 14;
        // Long localized actions move under the name, then wrap within the available row.
        Vertical = actionWidth + 194 > _availableWidth;
        _actions.CustomMinimumSize = new Vector2(Vertical ? 0 : actionWidth, 0);
        _actions.SizeFlagsHorizontal = Vertical ? SizeFlags.ExpandFill : SizeFlags.ShrinkEnd;
    }

    private void OnSubscribePressed()
    {
        if (FileId == 0) return;
        WorkshopSubscriber.Instance.Submit(new[] { (ManifestId, FileId) });
        Refresh(WorkshopSubscriber.Instance.Get(FileId));
        OnSingleSubscribe?.Invoke();
    }

    private void OnOpenWorkshopPressed()
    {
        try
        {
            string url = FileId != 0
                ? $"https://steamcommunity.com/sharedfiles/filedetails/?id={FileId}"
                : $"https://steamcommunity.com/workshop/browse/?appid=2868840&searchtext={Uri.EscapeDataString(ManifestId)}";
            OS.ShellOpen(url);
        }
        catch (Exception ex)
        {
            GD.PrintErr($"{ModuleInit.LogTag} OpenWorkshop failed: {ex}");
        }
    }
}