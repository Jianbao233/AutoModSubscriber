# AutoModSubscriber 项目状态

## 0.2.0 工坊更新（2026-12-12）

- 0.2.0 由游戏直接加载一个 DLL，版本差异见 [VERSION_BUNDLE.md](VERSION_BUNDLE.md)。最低支持 v0.107.1。使用同一包自动适配三个协议，含 v0.110.1 内嵌版本信息。九套 SDK 同 DLL 通过，v0.115.0 双进程回归通过。已向[原工坊条目](https://steamcommunity.com/sharedfiles/filedetails/?id=3750485606)提交同一包及中英文说明。Steam 已接收，审核和订阅端状态见 [验证记录](VALIDATION.md#工坊提交)。
- 联机弹窗先核对本机清单，区分缺失、禁用、版本冲突、加载失败和来源歧义。启用和禁用均由玩家点击触发，实际加载需要重启。单项及批量订阅走同一套核验，关闭弹窗不打断检查。
- 首次调整保留账号级开关快照。恢复位于设置 → 模组设置。原生存储写入需回读验证，通过后才清除快照。失败时保留备份以便重试。备份不包含其他游戏设置和存档。
- 17 种语言各 49 个键。双进程、离线回归及版本接口核验见 [VALIDATION.md](VALIDATION.md)。

## 0.1.6 及更早版本历史记录（以下路径和构建流程仅供旧版参考）

- 0.1.6 已于北京时间 2026-11-14 03:38:28 发布到既有公开工坊条目 3750485606；双 SDK 构建、154 项离线回归、23 组国际化实机渲染及 v0.113.0 Build 26625880 后台双进程原生 LAN 测试通过。详见 `VALIDATION.md`。未部署到日常游戏目录。
- 工坊统一分发包 4 文件、277492 字节，与已测 build/torelease/隔离副本及 release/AutoModSubscriber_v0.1.6.zip 一致；英/简中完整说明、标题、大小、public 及无分支范围经禁缓存 SDK 回读通过。游戏内为 17 种语言，工坊页面为英/简中两种；未重新下载订阅副本或增加下载实测结论。
- 同 ID 版本冲突从订阅/禁用列表分离；解析支持连字符 ID 与 beta 版本，歧义条目仅提示手动核对。
- 失败/超时任务可重试，订阅结果回调受任务身份保护；UI 统一按当前任务轮询，避免旧批次结束中断新重试。
- 禁用全部已安装来源，保存后回读核实；写入前/写入后故障均验证内存与磁盘回滚，无法确认回滚时明确提示。原生保存的 source 枚举使用 snake_case。
- UI 按用户反馈回归 Godot 默认 Theme / 原生控件，移除游戏弹窗纹理；增大字号、紧凑分区，单层列表滚动，三项底部操作固定可见；长名称提供 tooltip，禁用项文字可点击。已在未激活后台桌面完成 1600×900 游戏渲染截图和布局断言，并重跑后台双端回归。真实 Steam 下载本轮未覆盖。
- 仍为 g0.107.1/g0.111.0 两份实现；当前 0.113.0 正常选 g0.111.0，补丁 3/3。无需重写共享 loader。
- 国际化依据当前游戏 LocManager 的 17 个语言代码（含隐藏的 ara），每语种 29 条，共 493 条；优先跟随游戏设置，未知语言回退英文。共享 JSON 嵌入两份实现，DialogStrings 与原生主题统一到 src/UI；字体回退、阿拉伯语段落方向及混排隔离、长按钮换行均已实现，验证见 LOCALIZATION.md / VALIDATION.md。

## 历史状态（2026-09-16，非当前发布状态）

- **v0.1.5 开发中（未发布）**：接入**版本分发机制**，改为「启动器 + 实现」结构，
  目标是让工坊条目在全部 Steam 分支上通用，消除「正式版收到 beta 包体」的分发错位。
  完整约定见 `docs/VERSION_BUNDLE.md`。**游戏内联机待手动测试**。
- **v0.1.4 为工坊当前线上版本**（public-beta 渠道；正式版渠道绑的是 v0.1.2）。
- **已发布**：工坊 Workshop ID 3750485606（public）。
- **远端独立仓**：`https://github.com/Jianbao233/AutoModSubscriber`（已创建）。
- **功能完整**：进房 mod 不一致时弹双区块对话框——一键订阅工坊缺失 mod + 勾选禁用本机多余 mod。

## v0.1.5 结构变化（重要）

| 项 | v0.1.4 及以前 | v0.1.5 |
|---|---|---|
| 根目录 DLL | `AutoModSubscriber.dll`（本体） | `AutoModSubscriber.dll`（**启动器**，来自工具区 `ModVersionLoader`） |
| 本体位置 | 根目录 | `bin/g<游戏版本>/AutoModSubscriber.Impl.dll` |
| 装配件名 | `AutoModSubscriber` | 本体改为 `AutoModSubscriber.Impl`（避免与启动器同名冲突） |
| 入口 | `[ModInitializer]` 标注在 `ModuleInit` | 启动器反射调用 `ModuleInit.Initialize()`（特性已移除） |
| 版本真源 | `mod_manifest.json` 手写 | `.csproj` 的 `<Version>`，build.ps1 写回 manifest |
| 构建产物 | `.godot/.../AutoModSubscriber.dll` 直接拷进 mods | `build/mods/AutoModSubscriber/`（启动器 + manifest + bin/） |

**约定（必须遵守）**：`mod_manifest.json` 的 `version` 在所有版本目录之间必须完全一致，
否则联机比对依然会失败 —— 等于白做。

## 关键路径

- 主源码：`D:\A-Developing\main\sts2\STS2_mod\AutoModSubscriber\`
- 版本启动器（工具区，跨项目复用）：`D:\A-Developing\main\sts2\tools\ModVersionLoader\`
- 启动器验证（不启动游戏）：`D:\A-Developing\main\sts2\tools\ModVersionLoader.Tests\`
- 工坊 workspace：`STS2_mod/_workshop_workspaces/AutoModSubscriber/`（上传真源，见根 AGENTS.md 工坊表）
- 兼容目标：public-beta v0.111.0（README 兼容矩阵为准；v0.1.4 起 sidecar 挂载点迁移到握手阶段 `PeerVersionInfo.LocalDefault` / `HandshakeManager.TryReadHandshakeMessage`）

## 依赖（以 csproj 为准）

- TargetFramework: net9.0
- Godot.NET.Sdk 4.5.1
- Lib.Harmony（NuGet，当前 2.4.x 线）
- 直接 ref：`sts2.dll`、`0Harmony.dll`、`GodotSharp.dll`、`Steamworks.NET.dll`（游戏 `data_sts2_windows_x86_64/`）
- **HintPath 已于 2026-09-16 从 `K:\SteamLibrary\...` 改为 `F:\Steam\...`**（迁移遗留，此前在本机无法构建）

## 架构速记

- sidecar 协议：`otherMods` 塞 `__ams_host__` 哨兵 + manifestId → workshopFileId 映射（`src/Protocol/`）
- 拦截点（v0.110.0 已验证）：`NetHostGameService.SendMessage<InitialGameInfoMessage>` Prefix、`InitialGameInfoMessage.Deserialize` Postfix、`NErrorPopup.Create` Postfix
- 订阅流：SteamUGC（`src/Subscribe/`）；禁用：`src/Disable/`
- 与 MultiplayerTools（LanConnect）联动：`LanConnectAutoModSubscriberCompat.cs`（外部弹窗接管为大厅风格 UI，见 `D:\A-Developing\tmp\pr-body.md` 迁移的 PR 文案记录）

## 发布流程

1. `build.ps1 -StageWorkshop` 构建 → 打包 → 同步 `_workshop_workspaces/AutoModSubscriber/content/`
2. `ModUploader.exe upload -w <workspace 绝对路径>`
3. 回写 `创意工坊/工坊条目台账.md`

## 注意

- 本地化现位于 src/Localization 的 17 份嵌入式 JSON，统一由 src/UI/DialogStrings.cs 访问；旧版本专属 DialogStrings 已移除，早期 DESIGN.md 中的 localization/{eng,zho}/ui.json 结构已过时。
- 本机测试期间本地副本会遮蔽工坊同版本副本；联机双方需用同一份本地部署，或等新版上传工坊。
- `ClientModMismatchInterceptPatch.ExternalDialogHandler` 的 CS0649 警告是预期行为（由 LAN Connect 在运行时写入）。
