# 版本兼容机制

## 0.2.0 起

同一工坊条目向所有支持的游戏分支提供相同文件。Steam 负责下载，模组在游戏启动时根据接口选择适配逻辑，玩家无需重新订阅或手动选版本。

包体由 `AutoModSubscriber.dll` 和 `mod_manifest.json` 组成。Godot 由宿主初始化，因此项目关闭 `GodotPluginsInitializer`，保留脚本绑定。构建只引用 v0.107.1 SDK。游戏直接调用 `ModuleInit.Initialize`，没有按目录加载实现 DLL 的步骤。

`src/Compat/GameApi.cs` 和 `src/Compat/HandshakeApi.cs` 在已加载的游戏程序集中识别对应接口。以下版本范围以[实际测试的九套 SDK](VALIDATION.md) 为准。

| 游戏接口 | 本地版本信息 | 读取对端消息 | 差异来源 |
|---|---|---|---|
| 初始消息（v0.107.1、v0.108、v0.109.0） | `InitialGameInfoMessage.Basic` | `Deserialize` | `missingModsOnLocal` 和 `missingModsOnHost` |
| 内嵌版本信息（v0.110.1） | `InitialGameInfoMessage.Serialize` 前写入 `versionInfo.otherMods` | 该初始消息的 `Deserialize` 返回后读取 | `GetMissingModsOnLocal(false)` 和 `GetMissingModsOnRemote(false)` |
| 独立握手（已测 v0.111.0 至 v0.115.0） | `PeerVersionInfo.LocalDefault` | `HandshakeManager.TryReadHandshakeMessage` | `GetMissingModsOnLocal(false)` 和 `GetMissingModsOnRemote(false)` |

v0.110.1 虽提供 `PeerVersionInfo`，但尚无独立握手管理器。只处理初始消息，避免其他玩家记录和加入请求覆盖房间映射。

协议沿用 `otherMods` 中的可选映射，双方处理同一列表。每次读取都会重置上一房间的状态。`NetError.ModMismatch` 在 v0.107.1 和 v0.115.0 的值分别为 14 和 107，必须按运行时名称判断。

新版游戏通过 `ModStorage` 保存账号备份并使用 `ModHelper.OpenLink` 打开 HTTPS 工坊链接。缺少这些接口的旧版使用原生设置存储和 Steam 覆盖层，旧版离线时复制链接。不同存储之间不会自动迁移未恢复的备份，切换游戏分支前请先恢复。

[Mega Crit 工坊规则](https://megacrit.com/sts2-mod-rules/) 对运行时加载代码和原生库调用有限制。当前构建不依赖旧加载器。具体测试范围见 [验证记录](VALIDATION.md)。

---

# 历史机制（仅适用于 0.1.x 版本分发包）


> 目的：**玩家只需要订阅一次，Steam 给哪个分支发哪一版都能正常跑**，
> 不需要重新订阅、不需要挂 VPN、也不存在"下到错误包体"这件事。

## 要解决的问题

Steam 创意工坊一个条目只有一份内容。当 mod 需要针对不同游戏版本提供不同代码时，
常见做法是把不同版本的内容**绑定到不同的 Steam 分支**分发。这个做法不可靠：

- Steam 服务器会抽风，把正式版的包体发给 beta 分支玩家（反之亦然）；
- 玩家切分支后需要重新校验/重新下载，还可能拿到不匹配的那一份；
- 后果：联机时同一 mod 的版本字符串对不上，被判定「模组不匹配」而无法进房。

## 做法：一份包体，运行时选版本

```text
AutoModSubscriber/                      # 工坊条目内容 —— 所有分支字节完全相同
├── mod_manifest.json                   # 一份版本号 + min_game_version = 最低支持版本
├── AutoModSubscriber.dll               # ModVersionLoader 启动器（游戏只加载这一个）
└── bin/
    ├── g0.107.1/                       # 正式版（Latest Version 分支）实现
    │   └── AutoModSubscriber.Impl.dll
    └── g0.111.0/                       # public-beta 分支实现
        └── AutoModSubscriber.Impl.dll
```

原理：游戏只会加载 `<mod.path>/<manifest.id>.dll`（见 `ModManager.TryLoadMod`），
所以 `bin/` 下的实现不会被游戏误加载。启动器读游戏根目录的 `release_info.json`
得到当前游戏版本，挑出对应目录的实现 DLL，反射调用它的 `Initialize()`。

**关键：两套代码装在同一个包里、共用同一份 `mod_manifest.json`。**
所以不管 Steam 发的是哪一版，发到的都是同一个包、同一个版本号 —— 联机比对永远一致。

## 当前支持的游戏版本

| 游戏分支 | 版本 | 实现目录 | 挂载点 |
|---|---|---|---|
| Latest Version（正式版） | v0.107.1 | `bin/g0.107.1/` | `InitialGameInfoMessage.Basic` / `.Deserialize` |
| public-beta | v0.111.0 | `bin/g0.111.0/` | `PeerVersionInfo.LocalDefault` / `HandshakeManager.TryReadHandshakeMessage` |
| 2026-11-14 本机实测版本 | v0.113.0 / Build 26625880 | `bin/g0.111.0/` | 挂载点不变，后台双进程原生 LAN 验证通过 |

0.1.6 构建使用真实 `v0.107.1` SDK 和重发版 `v0.111.0+build24724944` SDK；启动器使用最低支持的 v0.107.1 SDK。v0.113.0 不需要新增重复实现或改写共享启动器。目录回退只负责选择实现，不能自动证明未来版本的 API 兼容性。当前验证边界见 `VALIDATION.md`。

两份实现必须分开，因为挂载点 API **互不兼容**：

- v0.111.0 移除了 `InitialGameInfoMessage.versionInfo` 字段 → 老代码编译不过；
- v0.107.x 没有 `HandshakeManager` → 新代码编译不过。

## 硬性约定（务必遵守）

1. **`mod_manifest.json` 的 `version` 在所有实现之间必须完全一致。**
   实现 A 写 `0.1.5-beta`、实现 B 写 `0.1.5` 的话，联机比对依然会不匹配，等于白做。
   `build.ps1` 会从 `.csproj` 的 `<Version>` 统一写回，**csproj 是唯一真源**。
2. **`min_game_version` 必须写「最低支持版本」，不能写最新版本。**
   实测教训：写 `0.111.0` 时，正式版 v0.107.1 直接拒绝加载整个 mod：

   ```
   [ERROR] Tried to load mod with id AutoModSubscriber, but its declared
           min game version 0.111.0 is higher than the current game version v0.107.1
   ```

   **这条在游戏源码里的确切行为**（`ModManager.TryLoadMod`）：

   ```csharp
   else if (!flag3)   // flag3 = 游戏版本 >= min_game_version
   {
       Log.Error($"... min game version ... is higher than the current game version ...");
       mod.state = ModLoadState.Failed;   // 直接判失败
   }
   ```

   这段判断发生在**加载程序集之前**（程序集加载在同一方法的更后面），所以
   `mod.state = Failed` 之后整个 mod 被跳过 —— **连根目录的启动器都不会被加载**，
   日志里不会出现任何 `[<ModId>/Loader]` 输出，只有那一行 ERROR。
   排查"启动器完全没日志"时，第一件事就是查 `min_game_version`。

3. **仓库里的 `mod_manifest.json` 必须与构建真源一致。**
   它是别人克隆后看到、也可能被手动打包上传的那一份；若停留在旧值（尤其
   `min_game_version` 偏高），手动打包就会踩上面那条。`build.ps1` 现在会**校验**
   仓库 manifest 的 `version` / `min_game_version`，不一致直接报错退出。

4. **根目录只能有一个 DLL**，且必须叫 `<ModId>.dll`（启动器）。`build.ps1` 会自检。
5. **实现 DLL 的装配件名必须是 `<ModId>.Impl`**，与启动器区分，避免同名装配件冲突。
6. **实现里不要用 `[ModInitializer]`**，入口交给启动器反射调用
   （签名：`public static void Initialize()`）。也**不要**用 `[ModuleInitializer]` ——
   它会在程序集被触碰时抢先执行，与启动器的显式调用形成双重初始化。

## 目录命名

`bin/g<游戏版本>`，点分版本号，例如 `bin/g0.107.1`、`bin/g0.111.0`。

选择顺序（见 `ModVersionLoader/VersionLoader.cs`）：
1. 精确命中游戏版本目录；
2. 否则取**不高于**游戏版本的最大者（例：游戏 v0.110.1 会回退到 `g0.107.1`）；
3. 否则退回 `bin/latest`；
4. 游戏版本读不出来时取可用的最高版本；
5. 都不成立 → **显式报错**，绝不静默跑错版本。

## 源码结构（多实现）

```text
src/                        共享代码（协议编解码、订阅、UI 控件，各版本一致）
src/versions/v107/          v0.107.x 专属：ModuleInit + 挂载点补丁 + UI
src/versions/v111/          v0.111.0 专属：ModuleInit + 挂载点补丁 + UI + Compat
```

`AutoModSubscriber.csproj` 用 `/p:GameCompat=<v107|v111>` 选择版本目录，
用 `/p:Sts2DataDir=<该版本 SDK 目录>` 选择编译所对的游戏 DLL。

游戏 SDK 按版本存档在 `D:\A-Developing\tools\sts2_sdk_by_version\`：

| 目录 | 来源 |
|---|---|
| `v0.107.1` | 正式版分支在装时从游戏目录抓取（真实 SDK） |
| `v0.111.0+build24724944` | 同版本号重发后的真实 SDK，0.1.6 的 v111 构建基线 |
| `v0.108` / `v0.109.0` / `v0.110.1` / `v0.111.0` | GDRE 快照 `tools/SL2_<版本>/.godot/mono/temp/bin/Debug/` |

## 新增一个游戏版本

1. 把该版本游戏的 `sts2.dll` 等存档到 `tools/sts2_sdk_by_version/v<版本>/`；
2. 在 `src/versions/` 下新建版本目录（从最接近的现有版本复制，改挂载点）；
3. 在 `build.ps1` 的 `$Targets` 里加一行；
4. 跑一次 `build.ps1`，自检会确认包体结构正确。

## 构建与本地测试

```powershell
.\build.ps1                    # 编译全部实现 + 打包 + 部署到本机 mods/
.\build.ps1 -NoLocalDeploy     # 只打包
.\build.ps1 -StageWorkshop     # 额外同步工坊 workspace 的 content/
```

产物：`build\mods\AutoModSubscriber\`，同时同步 `torelease\AutoModSubscriber\`。工坊 staging 仅在指定 `-StageWorkshop` 时更新。

> 游戏运行时 DLL 被占用，脚本会提前报错退出（不会留下半旧半新的目录）。

## 启动器位置

`D:\A-Developing\main\sts2\tools\ModVersionLoader\`（工具区，跨项目复用）。
其他 mod 接入：`dotnet build -c Release /p:LoaderAssemblyName=<ModId> /p:Sts2DataDir=<SDK>`

## 验证情况

### 2026-10-03：双分支游戏内实测（本地部署）

| 验证项 | 结果 |
|---|---|
| 版本解析 / 目录挑选逻辑自检（19 项） | ✅ 全部通过 |
| beta 环境（release_info=v0.111.0）→ 挑中 `g0.111.0` | ✅ |
| 正式版环境（release_info=v0.107.1）→ 挑中 `g0.107.1` | ✅ |
| 打包自检（根目录唯一 DLL、每个实现都在位） | ✅ |
| 游戏内 beta 实际加载（v0.111.0） | ✅ 启动器与实现均被调起，3/3 补丁生效 |
| 游戏内正式版实际加载（v0.107.1） | ✅ 启动器与实现均被调起，3/3 补丁生效 |

### 2026-10-10：双分支实测（**真实工坊分发**，本地部署移开）

发布 v0.1.5 后，把本地部署移开、只用 Steam 工坊订阅副本，两个分支各跑一次：

| 分支 | 加载来源 | 挑中实现 | 补丁 |
|---|---|---|---|
| public-beta v0.111.0 | 工坊 `3750485606` | `g0.111.0` | 3/3 ✅ |
| 正式版 v0.107.1 | 工坊 `3750485606` | `g0.107.1` | 3/3 ✅ |

**同一份工坊包体在两个分支各自挑到正确实现，无拒载、无版本错误。**

工坊实测日志（正式版 v0.107.1）：

```text
[INFO] Loading assembly DLL ...\workshop\content\2868840\3750485606\AutoModSubscriber.dll
[INFO] Calling initializer method of type ModVersionLoader.VersionLoader
[AutoModSubscriber] ModuleInit.Initialize() called
[AutoModSubscriber] version bundle: g0.107.1 selected by loader
[AutoModSubscriber] Harmony PatchAll done: hooked 3 method(s)
* Auto Mod Subscriber [AutoModSubscriber] (0.1.5) workshopId=3750485606
```

## 踩过的坑（改这个机制前务必先读）

1. **`min_game_version` 写最新版本 → 老分支整个 mod 被拒载。**
   写 `0.111.0` 时正式版 v0.107.1 直接报错不加载，连启动器都跑不到。
   必须写最低支持版本，`build.ps1` 已自动处理**并校验仓库 manifest**。
2. **启动器不能用 `GD.Print` 打日志（除非能确定在游戏内）。**
   脱离游戏进程调用是**原生崩溃**（0xC0000005），`try/catch` 抓不住。
   现在改由实现侧记录版本选择（经 `AMS_LOADER_SELECTED_VERSION` 环境变量传递）。
3. **实现里不要标 `[ModuleInitializer]`。**
   它会在程序集被触碰时抢先执行，与启动器的显式调用形成双重初始化。
4. **不要把 `sts2.dll` 的程序集版本当成游戏版本。** 已见 SDK 使用 `1.0.0.0` 和 `0.1.0.0`；当前游戏还注册了按程序集名解析 `sts2` 的 resolver。缺少这个 resolver 的严格离线加载失败，不能直接证明游戏内拒载。选择实现使用 `release_info.json`，兼容性还应核对实际 DLL 哈希并运行验证。

## 共用同一 loader 的项目

`tools\ModVersionLoader` 被以下项目共用（改 loader 会同时影响它们）：

| 项目 | 实现目录 | 说明 |
|---|---|---|
| `AutoModSubscriber` | `g0.107.1` + `g0.111.0` | 挂载点 API 不兼容，必须两份 |
| `LoadOrderManager` | `g0.107.1` | 纯 UI 工具，不碰握手 API，一份够用（beta 实测回退加载正常） |
| `PhoneticEnglish` | `g0.107.1` + `g0.111.0` | |
| `StandardSeedHost` | `g0.107.1` + `g0.111.0` | |

**判断"要不要多份实现"的标准**：看实现是否引用随游戏版本变动的 API
（联机握手、`InitialGameInfoMessage`、`PeerVersionInfo` 等）。不引用的话，
一份最低版本实现 + 门槛写最低，就能在所有分支上回退加载。
