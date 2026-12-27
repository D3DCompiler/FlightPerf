<#
  afl_parse.ps1 —— 解析 X-Plane 的 .afl 叶型极曲线

  文件是文本:头部若干行参数,随后一行 "alpha cl cd cm:",再跟 −180°~+180° 的逐度数据。
  可提取:
    CLmax      最大升力系数(取 −5°~+25° 区间)
    cd0        零升阻力系数(CL≈0 处的 cd)
    k          诱导阻力因子(由 cd = cd0 + k·CL² 拟合)
    e          奥斯瓦尔德效率因子(e = 1/(k·π·AR),需配合展弦比)

  用途:把程序里"标定/估计"的襟翼 CLmax 与 cd0 换成叶型的真实数据。
#>
param(
    [Parameter(Mandatory=$true)][string]$AflFile
)

$ErrorActionPreference = 'Stop'

$lines = Get-Content -LiteralPath $AflFile -Encoding UTF8
$start = -1
for ($i = 0; $i -lt $lines.Count; $i++) {
    if ($lines[$i] -match 'alpha\s+cl\s+cd') { $start = $i + 1; break }
}
if ($start -lt 0) { throw "未找到 alpha/cl/cd 表:$AflFile" }

$rows = @()
for ($i = $start; $i -lt $lines.Count; $i++) {
    $t = $lines[$i].Trim()
    if (-not $t) { continue }
    $p = $t -split '\s+'
    if ($p.Count -lt 3) { continue }
    $a = 0.0; $c = 0.0; $d = 0.0
    if (-not [double]::TryParse($p[0], [ref]$a)) { continue }
    if (-not [double]::TryParse($p[1], [ref]$c)) { continue }
    if (-not [double]::TryParse($p[2], [ref]$d)) { continue }
    $rows += [pscustomobject]@{ A = $a; Cl = $c; Cd = $d }
}
if ($rows.Count -eq 0) { throw "解析不到数据行:$AflFile" }

# 只在可用迎角范围找 CLmax(−5°~+25°),避免拿到失速后的异常值
$use = $rows | Where-Object { $_.A -ge -5 -and $_.A -le 25 }
$clMax = ($use | Measure-Object -Property Cl -Maximum).Maximum

# cd0:取 |CL| 最小处的 cd
$best = $use | Sort-Object { [Math]::Abs($_.Cl) } | Select-Object -First 1
$cd0 = $best.Cd

# 拟合 cd = cd0 + k·CL²  (最小二乘,只取线性段 CL 0.2~0.9)
$fit = $use | Where-Object { $_.Cl -ge 0.2 -and $_.Cl -le 0.9 }
$k = $null
if ($fit.Count -ge 3) {
    $sxx = 0.0; $sxy = 0.0
    foreach ($r in $fit) { $x = $r.Cl * $r.Cl; $sxx += $x * $x; $sxy += $x * ($r.Cd - $cd0) }
    $n = $fit.Count
    $sx = 0.0; $s = 0.0
    foreach ($r in $fit) { $sx += $r.Cl * $r.Cl; $s += ($r.Cd - $cd0) }
    $den = $n * $sxx - $sx * $sx
    if ([Math]::Abs($den) -gt 1e-12) { $k = ($n * $sxy - $sx * $s) / $den }
}

"{0}: CLmax={1:F3}  cd0={2:F5}  k={3}" -f `
  [System.IO.Path]::GetFileNameWithoutExtension($AflFile), $clMax, $cd0,
  $(if ($k) { [Math]::Round($k, 5) } else { '?' })
