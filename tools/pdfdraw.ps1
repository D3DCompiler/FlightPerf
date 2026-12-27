<#
  pdfdraw.ps1 —— 提取 PDF 指定内容流的矢量路径,并渲染成字符图

  为什么需要:空客 ACAP 的三视图是按比例绘制的,尺寸标注齐全(总长、翼展、平尾翼展),
  但**尾翼站位没有以文字给出**。要把平尾力臂量出来,只能读矢量线段本身。
  本机没有 PDF 渲染器,所以这里把线段栅格化成字符图,便于目视判读与按比例量取。

  用法: pdfdraw.ps1 -Path x.pdf -StreamIndex 46 -OutFile draw.txt [-Width 150] [-Height 55]
#>
param(
    [Parameter(Mandatory = $true)][string]$Path,
    [Parameter(Mandatory = $true)][int]$StreamIndex,
    [Parameter(Mandatory = $true)][string]$OutFile,
    [int]$Width = 150,
    [int]$Height = 55
)

$ErrorActionPreference = 'Stop'
$latin = [System.Text.Encoding]::GetEncoding(28591)
$bytes = [System.IO.File]::ReadAllBytes($Path)

function Find-Bytes([byte[]]$hay, [byte[]]$needle, [int]$start) {
    $n = $needle.Length; $limit = $hay.Length - $n
    for ($i = $start; $i -le $limit; $i++) {
        if ($hay[$i] -eq $needle[0]) {
            $ok = $true
            for ($j = 1; $j -lt $n; $j++) { if ($hay[$i + $j] -ne $needle[$j]) { $ok = $false; break } }
            if ($ok) { return $i }
        }
    }
    return -1
}

$streamTag = $latin.GetBytes('stream')
$endTag = $latin.GetBytes('endstream')

# ---- 取出第 StreamIndex 个"内容流" ----
$pos = 0; $idx = 0; $target = $null
while ($true) {
    $st = Find-Bytes $bytes $streamTag $pos
    if ($st -lt 0) { break }
    $p = $st + 6
    if ($p -lt $bytes.Length -and $bytes[$p] -eq 13) { $p++ }
    if ($p -lt $bytes.Length -and $bytes[$p] -eq 10) { $p++ }
    $en = Find-Bytes $bytes $endTag $p
    if ($en -lt 0) { break }
    $len = $en - $p
    if ($len -gt 2) {
        try {
            $ms = New-Object System.IO.MemoryStream
            $chunk = New-Object byte[] $len
            [Array]::Copy($bytes, $p, $chunk, 0, $len)
            $ms.Write($chunk, 2, $chunk.Length - 2); $ms.Position = 0
            $ds = New-Object System.IO.Compression.DeflateStream($ms, [System.IO.Compression.CompressionMode]::Decompress)
            $outMs = New-Object System.IO.MemoryStream
            $ds.CopyTo($outMs); $ds.Dispose(); $ms.Dispose()
            $txt = $latin.GetString($outMs.ToArray()); $outMs.Dispose()
            if ($txt -match '\bTj\b|\bTJ\b|\bTm\b') {
                $idx++
                if ($idx -eq $StreamIndex) { $target = $txt; break }
            }
        } catch { }
    }
    $pos = $en + 9
}
if (-not $target) { throw "未找到第 $StreamIndex 个内容流" }

# ---- 解析路径操作数,收集线段 ----
$numRe = [regex]'[-+]?(?:\d+\.?\d*|\.\d+)'
$tokRe = [regex]'[-+]?(?:\d+\.?\d*|\.\d+)|[A-Za-z''"*]+'
$segs = New-Object System.Collections.ArrayList
$ops = New-Object System.Collections.ArrayList
$curX = 0.0; $curY = 0.0; $startX = 0.0; $startY = 0.0

foreach ($m in $tokRe.Matches($target)) {
    $tok = $m.Value
    if ($tok -match '^[-+.\d]') { [void]$ops.Add([double]$tok); continue }
    switch ($tok) {
        'm' { if ($ops.Count -ge 2) { $curX = $ops[$ops.Count-2]; $curY = $ops[$ops.Count-1]; $startX = $curX; $startY = $curY } }
        'l' { if ($ops.Count -ge 2) {
                $nx = $ops[$ops.Count-2]; $ny = $ops[$ops.Count-1]
                [void]$segs.Add(@{ x1=$curX; y1=$curY; x2=$nx; y2=$ny })
                $curX = $nx; $curY = $ny } }
        'c' { if ($ops.Count -ge 6) {
                $nx = $ops[$ops.Count-2]; $ny = $ops[$ops.Count-1]
                [void]$segs.Add(@{ x1=$curX; y1=$curY; x2=$nx; y2=$ny })
                $curX = $nx; $curY = $ny } }
        'v' { if ($ops.Count -ge 4) {
                $nx = $ops[$ops.Count-2]; $ny = $ops[$ops.Count-1]
                [void]$segs.Add(@{ x1=$curX; y1=$curY; x2=$nx; y2=$ny })
                $curX = $nx; $curY = $ny } }
        'y' { if ($ops.Count -ge 4) {
                $nx = $ops[$ops.Count-2]; $ny = $ops[$ops.Count-1]
                [void]$segs.Add(@{ x1=$curX; y1=$curY; x2=$nx; y2=$ny })
                $curX = $nx; $curY = $ny } }
        're' { if ($ops.Count -ge 4) {
                $rx = $ops[$ops.Count-4]; $ry = $ops[$ops.Count-3]; $rw = $ops[$ops.Count-2]; $rh = $ops[$ops.Count-1]
                [void]$segs.Add(@{ x1=$rx; y1=$ry; x2=($rx+$rw); y2=$ry })
                [void]$segs.Add(@{ x1=($rx+$rw); y1=$ry; x2=($rx+$rw); y2=($ry+$rh) })
                [void]$segs.Add(@{ x1=($rx+$rw); y1=($ry+$rh); x2=$rx; y2=($ry+$rh) })
                [void]$segs.Add(@{ x1=$rx; y1=($ry+$rh); x2=$rx; y2=$ry }) } }
    }
    $ops.Clear()
}

Write-Host ("  线段 $($segs.Count) 条")
if ($segs.Count -eq 0) { throw '该流没有路径线段' }

# 用**分位数**包围盒:图框与标注引线会让极值远离实际图形,
# 取 1%~99% 分位可把它们排除。
$xs = @($segs | ForEach-Object { $_.x1; $_.x2 } | Sort-Object)
$ys = @($segs | ForEach-Object { $_.y1; $_.y2 } | Sort-Object)
$lo = [int]($xs.Count * 0.01); $hi = [int]($xs.Count * 0.99) - 1
$minX = $xs[$lo]; $maxX = $xs[$hi]
$ys2 = $ys; $lo2 = [int]($ys2.Count * 0.01); $hi2 = [int]($ys2.Count * 0.99) - 1
$minY = $ys2[$lo2]; $maxY = $ys2[$hi2]
Write-Host ("  包围盒 x[$([Math]::Round($minX,1)) .. $([Math]::Round($maxX,1))]  y[$([Math]::Round($minY,1)) .. $([Math]::Round($maxY,1))]")

# ---- 栅格化 ----
# PowerShell 对 char[,] 的 $g[$r,$c] 索引会解析失败,改成一维数组
$grid = New-Object 'char[]' ($Height * $Width)
for ($i=0; $i -lt $grid.Length; $i++) { $grid[$i] = ' ' }
$sx = ($Width - 1) / [Math]::Max(1e-9, ($maxX - $minX))
$sy = ($Height - 1) / [Math]::Max(1e-9, ($maxY - $minY))
$scale = [Math]::Min($sx, $sy * 2.0)
foreach ($s in $segs) {
    $n = [int][Math]::Ceiling([Math]::Max([Math]::Abs($s.x2-$s.x1), [Math]::Abs($s.y2-$s.y1)) * $scale * 2)
    if ($n -lt 1) { $n = 1 }
    if ($n -gt 4000) { $n = 4000 }
    for ($i=0; $i -le $n; $i++) {
        $t = $i / [double]$n
        $x = $s.x1 + ($s.x2-$s.x1)*$t
        $y = $s.y1 + ($s.y2-$s.y1)*$t
        $c = [int][Math]::Round(($x-$minX)*$scale)
        $r = [int][Math]::Round(($maxY-$y)*$scale)
        if ($c -ge 0 -and $c -lt $Width -and $r -ge 0 -and $r -lt $Height) { $grid[$r * $Width + $c] = '#' }
    }
}
$sb = New-Object System.Text.StringBuilder
for ($r=0; $r -lt $Height; $r++) {
    $line = New-Object System.Text.StringBuilder
    for ($c=0; $c -lt $Width; $c++) { [void]$line.Append($grid[$r * $Width + $c]) }
    [void]$sb.AppendLine($line.ToString().TrimEnd())
}
[System.IO.File]::WriteAllText($OutFile, $sb.ToString(), (New-Object System.Text.UTF8Encoding($false)))
Write-Host ("  字符图 $Width x $Height -> $OutFile")
