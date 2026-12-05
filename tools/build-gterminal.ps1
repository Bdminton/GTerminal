# 编译 GTerminal 插件
#
# 用法（仓库放在游戏目录里时，直接跑）:
#   powershell -ExecutionPolicy Bypass -File tools\build-gterminal.ps1
#
# 仓库不在游戏目录里时，用 -GameDir 指定游戏根目录（含 CasualtiesUnknown_Data 的那层）:
#   powershell -ExecutionPolicy Bypass -File tools\build-gterminal.ps1 -GameDir "D:\Steam\steamapps\common\Casualties Unknown"
#
# 产物: <仓库根>\out\GTerminal.dll
param(
    [string]$GameDir = ""
)

$ErrorActionPreference = "Stop"
$repoRoot = Split-Path -Parent $PSScriptRoot

# 没指定游戏目录时自动找：仓库本身在游戏目录里，或者仓库的父目录是游戏目录
if ([string]::IsNullOrWhiteSpace($GameDir)) {
    if (Test-Path (Join-Path $repoRoot "CasualtiesUnknown_Data\Managed\Assembly-CSharp.dll")) {
        $GameDir = $repoRoot
    } elseif (Test-Path (Join-Path (Split-Path -Parent $repoRoot) "CasualtiesUnknown_Data\Managed\Assembly-CSharp.dll")) {
        $GameDir = Split-Path -Parent $repoRoot
    } else {
        throw "找不到游戏目录。请用 -GameDir 指定（含 CasualtiesUnknown_Data 的那层）。"
    }
}

$managed = Join-Path $GameDir "CasualtiesUnknown_Data\Managed"
$core = Join-Path $GameDir "BepInEx\core"
foreach ($need in @(
    (Join-Path $managed "Assembly-CSharp.dll"),
    (Join-Path $core "BepInEx.dll"),
    (Join-Path $core "0Harmony.dll")
)) {
    if (-not (Test-Path $need)) { throw "缺少引用文件: $need" }
}

# 只用 .NET SDK 自带的 Roslyn，不需要 NuGet / 联网
$sdkCsc = Get-ChildItem "C:\Program Files\dotnet\sdk" -Directory -ErrorAction SilentlyContinue |
          Sort-Object Name -Descending |
          ForEach-Object { Join-Path $_.FullName "Roslyn\bincore\csc.dll" } |
          Where-Object { Test-Path $_ } |
          Select-Object -First 1
if (-not $sdkCsc) { throw "没找到 dotnet SDK 里的 csc.dll，请安装 .NET SDK 8+" }

$nsRef = Get-ChildItem "C:\Program Files\dotnet\packs\NETStandard.Library.Ref" -Directory -ErrorAction SilentlyContinue |
         Sort-Object Name -Descending |
         ForEach-Object { Join-Path $_.FullName "ref\netstandard2.1" } |
         Where-Object { Test-Path $_ } |
         Select-Object -First 1
if (-not $nsRef) { throw "没找到 netstandard2.1 参考程序集（.NET SDK 自带）" }

# 兼容两种仓库布局：
#   发布仓库:  <repo>\GTerminal\src
#   本地工作区: <repo>\tools\gterminal\src
$src = Join-Path $repoRoot "GTerminal\src"
if (-not (Test-Path $src)) { $src = Join-Path $PSScriptRoot "gterminal\src" }
if (-not (Test-Path $src)) { throw "找不到源码目录（GTerminal\src 或 tools\gterminal\src）" }
$outDir = Join-Path $repoRoot "out"
if (-not (Test-Path $outDir)) { New-Item -ItemType Directory -Path $outDir | Out-Null }
$out = Join-Path $outDir "GTerminal.dll"

$gameRefs = @(
    "Assembly-CSharp.dll",
    "UnityEngine.dll",
    "UnityEngine.CoreModule.dll",
    "UnityEngine.IMGUIModule.dll",
    "UnityEngine.InputLegacyModule.dll",
    "UnityEngine.UIModule.dll",
    "UnityEngine.UI.dll",
    "UnityEngine.TextRenderingModule.dll",
    "UnityEngine.TextCoreTextEngineModule.dll",
    "Unity.TextMeshPro.dll",
    "UnityEngine.UnityWebRequestModule.dll"
)

$cscArgs = @(
    $sdkCsc, "-nologo", "-noconfig", "-nostdlib+", "-t:library", "-langversion:9.0",
    "-out:$out", "-debug:portable", "-optimize+",
    "-r:$(Join-Path $core 'BepInEx.dll')",
    "-r:$(Join-Path $core '0Harmony.dll')"
)
foreach ($n in $gameRefs) { $cscArgs += "-r:$(Join-Path $managed $n)" }
foreach ($r in Get-ChildItem $nsRef -Filter *.dll) { $cscArgs += "-r:$($r.FullName)" }
$cscArgs += (Get-ChildItem $src -Filter *.cs -Recurse | ForEach-Object { $_.FullName })

& dotnet @cscArgs
if ($LASTEXITCODE -ne 0) { throw "编译失败" }

"编译完成: $out"
"游戏目录: $GameDir"
"安装方法: 把 GTerminal.dll 复制到 $GameDir\BepInEx\plugins\GTerminal\"
