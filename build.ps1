param(
    [string]$GodotExe   = "D:\A-Developing\tools\Godot_v4.5.1\Godot_v4.5.1\Godot_v4.5.1-stable_mono_win64.exe",
    [string]$Config     = "Release",
    [string]$GameDir    = "F:\Steam\steamapps\common\Slay the Spire 2",
    [string]$SdkRoot    = "D:\A-Developing\tools\sts2_sdk_by_version",
    [switch]$NoLocalDeploy,
    [switch]$StageWorkshop
)

$ErrorActionPreference = "Stop"
$ProjectRoot = $PSScriptRoot
$ModId       = "AutoModSubscriber"

# A single assembly targets the oldest supported SDK. GameApi resolves the native handshake.
$minGameVersion = "0.107.1"
$sdkDir = Join-Path $SdkRoot "v$minGameVersion"
Write-Host "=== $ModId Build (single DLL) ===" -ForegroundColor Cyan
$csprojPath = Join-Path $ProjectRoot "$ModId.csproj"
[xml]$csproj = Get-Content $csprojPath
$modVersion = ($csproj.Project.PropertyGroup.Version | Where-Object { $_ } | Select-Object -First 1)
if (-not $modVersion) { throw "Could not read <Version> from $csprojPath" }
Write-Host "Mod version: $modVersion" -ForegroundColor Cyan

$manifestSrc = Join-Path $ProjectRoot "mod_manifest.json"
$srcManifest = Get-Content $manifestSrc -Raw | ConvertFrom-Json
$drift = @()
if ($srcManifest.version -ne $modVersion) {
    $drift += "version：仓库=$($srcManifest.version) / csproj=$modVersion"
}
if ($srcManifest.min_game_version -ne $minGameVersion) {
    $drift += "min_game_version：仓库=$($srcManifest.min_game_version) / 应为=$minGameVersion"
}
if ($drift.Count -gt 0) {
    Write-Host ""
    Write-Host "  仓库 mod_manifest.json 与构建真源不一致：" -ForegroundColor Red
    $drift | ForEach-Object { Write-Host "    - $_" -ForegroundColor Red }
    Write-Host "  请先把仓库 manifest 改成上面的值再构建。" -ForegroundColor Red
    Write-Host "  （min_game_version 偏高会让低于该版本的游戏分支整包拒载本 mod）" -ForegroundColor DarkGray
    exit 1
}
Write-Host "仓库 manifest 校验通过（version / min_game_version 一致）" -ForegroundColor Green

if (-not (Test-Path -LiteralPath "$sdkDir\sts2.dll")) { throw "Missing SDK: $sdkDir" }
dotnet build $csprojPath -c $Config --nologo -v q "/p:Sts2DataDir=$sdkDir"
if ($LASTEXITCODE -ne 0) { throw "build failed" }

function Reset-ModPackage([string]$parent, [string]$name) {
    $root = (Resolve-Path -LiteralPath $parent).Path
    $path = [IO.Path]::GetFullPath((Join-Path $root $name))
    if ((Split-Path $path -Parent) -ne $root -or (Split-Path $path -Leaf) -ne $name) { throw "Unexpected target $path" }
    if (Test-Path -LiteralPath $path) {
        if ((Get-Item -LiteralPath $path).Attributes -band [IO.FileAttributes]::ReparsePoint) { throw "Linked target $path" }
        Remove-Item -LiteralPath $path -Recurse -Force
    }
    New-Item -ItemType Directory -Path $path | Out-Null
    return $path
}
$dll = Join-Path $ProjectRoot ".godot\mono\temp\bin\$Config\$ModId.dll"
if (-not (Test-Path -LiteralPath $dll)) { throw "Missing $dll" }
New-Item -ItemType Directory -Force -Path "$ProjectRoot\build\mods","$ProjectRoot\torelease" | Out-Null
$stageRoot = Reset-ModPackage "$ProjectRoot\build\mods" $ModId
Copy-Item -LiteralPath $dll,$manifestSrc -Destination $stageRoot
$releaseStage = Reset-ModPackage "$ProjectRoot\torelease" $ModId
Copy-Item "$stageRoot\*" $releaseStage -Force
if (@(Get-ChildItem -LiteralPath $releaseStage).Count -ne 2) { throw "Unexpected package contents" }

# --- 7. 本地部署 -------------------------------------------------------------
if (-not $NoLocalDeploy) {
    $localMods = Join-Path $GameDir "mods"
    if (-not (Test-Path $localMods)) { throw "mods folder not found: $localMods" }
    $target = Join-Path $localMods $ModId

    $running = Get-Process -Name "SlayTheSpire2" -ErrorAction SilentlyContinue
    if ($running) {
        Write-Host ""
        Write-Host "  游戏正在运行（PID $($running.Id -join ', ')），mod 文件被占用，无法部署。" -ForegroundColor Red
        Write-Host "  请先完全退出游戏，再重新运行本脚本。" -ForegroundColor Red
        Write-Host "  （包体已组装好，位于 $stageRoot）" -ForegroundColor DarkGray
        exit 1
    }

    $target = Reset-ModPackage $localMods $ModId
    Copy-Item "$stageRoot\*" $target -Recurse -Force
    Write-Host "  OK  deployed to $target" -ForegroundColor Green
}

# --- 8. 同步工坊 workspace（上传真源，不自动上传） ---------------------------
if ($StageWorkshop) {
    Write-Host "Staging workshop workspace content..." -ForegroundColor Yellow
    $wsContent = Join-Path (Split-Path $ProjectRoot -Parent) "_workshop_workspaces\$ModId\content"
    if (-not (Test-Path (Split-Path $wsContent -Parent))) {
        throw "workshop workspace not found: $(Split-Path $wsContent -Parent)"
    }
    $wsContent = Reset-ModPackage (Split-Path $wsContent -Parent) "content"
    Copy-Item "$releaseStage\*" $wsContent -Recurse -Force
    Write-Host "  OK  $wsContent" -ForegroundColor Green
    Write-Host "      上传请另行执行 ModUploader（本脚本不自动上传）" -ForegroundColor DarkGray
}

Write-Host ""
Write-Host "Package: $stageRoot" -ForegroundColor Green
Get-ChildItem $stageRoot -Recurse -File | ForEach-Object {
    Write-Host ("  {0,-44} {1,8} bytes" -f $_.FullName.Replace("$stageRoot\", ""), $_.Length)
}
Write-Host ""
Write-Host "Build complete." -ForegroundColor Green
