# 由 GTerminal\data\translations.tsv 生成 GTerminal\src\Translations.cs
#
# 用法: powershell -ExecutionPolicy Bypass -File tools\gen-translations.ps1
#
# 说明:
#   translations.tsv 每行 "英文原文 <TAB> 中文译文 [<TAB> 备注]"，以 # 开头为注释。
#   生成物 Translations.cs 已提交到仓库，只有改了 tsv 才需要重跑本脚本。
$ErrorActionPreference = "Stop"
$repoRoot = Split-Path -Parent $PSScriptRoot

$tsv = Join-Path $repoRoot "GTerminal\data\translations.tsv"
$cs  = Join-Path $repoRoot "GTerminal\src\Translations.cs"
if (-not (Test-Path $tsv)) { throw "找不到 $tsv" }

$map = [ordered]@{}
foreach ($line in [IO.File]::ReadAllLines($tsv, [Text.Encoding]::UTF8)) {
    if ([string]::IsNullOrWhiteSpace($line)) { continue }
    if ($line.TrimStart().StartsWith("#")) { continue }
    $parts = $line.Split("`t")
    if ($parts.Length -lt 2) { Write-Warning "跳过分隔不对的行: $line"; continue }
    $en = $parts[0]
    $zh = $parts[1]
    if ($map.Contains($en)) { $map[$en] = $zh } else { $map.Add($en, $zh) }
}

function Esc([string]$s) {
    return $s.Replace('\', '\\').Replace('"', '\"').Replace("`r", '').Replace("`n", '\n')
}

$sb = New-Object System.Text.StringBuilder
[void]$sb.AppendLine("// 自动生成：tools/gen-translations.ps1")
[void]$sb.AppendLine("// 请修改 GTerminal/data/translations.tsv，而不是这个文件")
[void]$sb.AppendLine("using System.Collections.Generic;")
[void]$sb.AppendLine("")
[void]$sb.AppendLine("namespace GTerminal")
[void]$sb.AppendLine("{")
[void]$sb.AppendLine("    internal static class Tr")
[void]$sb.AppendLine("    {")
[void]$sb.AppendLine("        private static readonly Dictionary<string, string> Map = new Dictionary<string, string>")
[void]$sb.AppendLine("        {")
foreach ($k in $map.Keys) {
    [void]$sb.AppendLine("            { `"$(Esc $k)`", `"$(Esc $map[$k])`" },")
}
[void]$sb.AppendLine("        };")
[void]$sb.AppendLine("")
[void]$sb.AppendLine("        /// <summary>查表翻译；没收录的返回原文。</summary>")
[void]$sb.AppendLine("        internal static string Get(string s)")
[void]$sb.AppendLine("        {")
[void]$sb.AppendLine("            if (string.IsNullOrEmpty(s)) return s;")
[void]$sb.AppendLine("            string r;")
[void]$sb.AppendLine("            return Map.TryGetValue(s, out r) ? r : s;")
[void]$sb.AppendLine("        }")
[void]$sb.AppendLine("    }")
[void]$sb.AppendLine("}")
[IO.File]::WriteAllText($cs, $sb.ToString(), (New-Object System.Text.UTF8Encoding $false))

"生成完成: $cs"
"词条数: $($map.Count)"
