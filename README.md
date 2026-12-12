# AutoModSubscriber

[![Steam Workshop](https://img.shields.io/badge/Steam_Workshop-3750485606-blue)](https://steamcommunity.com/sharedfiles/filedetails/?id=3750485606)
[![License: MIT](https://img.shields.io/badge/License-MIT-green.svg)](#license)

> Slay the Spire 2 multiplayer mod-mismatch resolver.

[English](#english) · [中文](#中文)

---

## English

**0.2.0** replaces the multiplayer mod mismatch error with a dialog. No settings change until you select an action.

- **Installed but disabled** — enable one or all matching mods, even without Steam. Different versions, failed loads and ambiguous sources require manual review.
- **Missing** — subscribe to Workshop mods the host can identify, including direct dependencies. Without a Workshop ID, use the search button. Only subscribe to mods you trust.
- **Extra** — select local mods to disable. A version mismatch alone never offers a disable action.

**Restart manually before rejoining.** An item counts as ready for next launch only after the game recognizes the requested manifest, Workshop item and version (if known), and the saved enable flag is verified. Dependencies or game version requirements can still prevent loading.

### Restore

Before the first adjustment, a snapshot of this account’s mod switches is saved. Later changes and restarts keep that original snapshot. Under **Settings → Mod Settings → Restore pre-multiplayer settings**, confirm and restart. This restores the original switches even if you changed them manually since the backup. New Workshop mods added through this dialog are disabled when matched. Files and subscriptions are kept. A successful restore clears the snapshot.

### Compatibility and installation

All supported Steam branches receive the same DLL. At startup it selects the initial message, nested version information or dedicated handshake supported by the running game. Install on both ends to exchange Workshop IDs and direct dependencies. A client-only install still offers local switches and Workshop search. The client clears the prior mapping at every handshake.

Minimum game version **0.107.1**. See [validation](docs/VALIDATION.md) for SDK checks and two-process v0.115.0 LAN tests. The dialog follows the game language with [17 embedded translations](docs/LOCALIZATION.md).

For manual installation, replace the old AutoModSubscriber directory under the game's mods folder with the one in the ZIP. It contains only `AutoModSubscriber.dll` and `mod_manifest.json`. Avoid installing a second copy alongside a [Workshop subscription](https://steamcommunity.com/sharedfiles/filedetails/?id=3750485606). The Workshop release may be older.

### Build

Use .NET 9 and a reference directory containing `v0.107.1/sts2.dll` with the matching GodotSharp, Steamworks.NET and Harmony assemblies. The build checks the manifest against the project version. Omitting `-NoLocalDeploy` also deploys to your local game.

```powershell
.\build.ps1 -SdkRoot "D:\SDKs" -NoLocalDeploy
dotnet run --project tests/AutoModSubscriber.OfflineTests.csproj -c Release
```

## 中文

**0.2.0** 在加入房间遇到模组不一致时，先检查本机安装和启用状态。弹窗本身不会更改设置。

- **已安装，已禁用** 的模组可以单独启用或全部启用，无需重新订阅，也无需 Steam 在线。版本冲突、加载失败、同名多来源会单独提示，请手动核对。
- **本机缺少** 的模组可按房主提供的工坊编号订阅，弹窗也会检查直接前置。没有工坊编号时可以打开工坊搜索。请只订阅你信任的模组。
- **本机多出** 的模组可以勾选禁用。仅版本不同的模组不会列为多余项。

**操作完成后请手动重启游戏，再加入房间。** 即使 Steam 已报告安装成功，还要核对游戏识别到的模组 ID、工坊来源、已知版本，并回读确认启用开关已保存，才会计入下次加载数量。重启时仍需满足依赖和游戏版本要求。

### 恢复联机前配置

第一次通过本模组调整前，会按账号备份模组开关。连续调整或重启都会保留第一次的备份。进入 **设置 → 模组设置 → 恢复联机前配置**，确认后重启游戏。

恢复会把备份里原有模组的开关恢复到当时的状态，包括之后手动改过的开关。期间通过本模组新增、且能匹配工坊来源的模组会被禁用，订阅和文件保留。恢复成功后清除该次备份。

### 兼容性与安装

最低游戏版本为 **0.107.1**。所有支持的游戏分支使用同一份 0.2.0 包。启动时由模组根据游戏接口自动选择旧版初始消息、内嵌版本信息或独立握手，切换分支无需重新订阅。双方都安装时可传递工坊编号和直接依赖。仅客机安装时，仍能处理本机开关和搜索工坊。每次握手都会清理上一房间的映射。

手动安装时，用压缩包中的 AutoModSubscriber 目录替换游戏 mods 下的旧目录。包中只有 `AutoModSubscriber.dll` 和 `mod_manifest.json`。请避免和[工坊订阅版](https://steamcommunity.com/sharedfiles/filedetails/?id=3750485606)重复安装。工坊版本可能与本分支不同。

构建需要 .NET 9 及 v0.107.1 游戏引用程序集，命令见上方 Build。使用 `-NoLocalDeploy` 只生成本地包，省略该参数会部署到游戏目录。

[验证范围](docs/VALIDATION.md) · [语言支持](docs/LOCALIZATION.md) · [版本兼容说明](docs/VERSION_BUNDLE.md)

## Author / 作者

`@Bilibili我叫煎包`

- Bilibili: <https://space.bilibili.com/234054413>
- QQ Group / QQ 群: `1029172361`

## License

MIT
