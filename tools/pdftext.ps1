<#
  pdftext.ps1 —— 从 PDF 中提取文本(离线,仅用 .NET 自带能力)

  为什么需要它:本机的联网读取工具不接受 application/pdf,而这台机器上
  没有 pdftotext / Ghostscript / Python(仅 Store 占位符)/ Word COM,
  而权威数据源(EASA 型号合格证数据单、空客 ACAP 机场规划手册)全是 PDF。

  做法:
    1) 找出所有 stream 对象,去掉 zlib 两字节头后用 DeflateStream 解压;
    2) 逐个内容流做词法切分,跟踪文本矩阵(Tm / Td / TD / T*);
    3) **按内容流分别重建行** —— 不同页的坐标系是独立的,把所有流混在一起
       按 y 分组会把各页文字搅成一团;
    4) 每个流内按 y 分行、行内按 x 排序。

  用法: pdftext.ps1 -Path x.pdf -OutFile x.txt
#>
param(
    [Parameter(Mandatory = $true)][string]$Path,
    [Parameter(Mandatory = $true)][string]$OutFile,
    [switch]$Coords
)

$ErrorActionPreference = 'Stop'
$latin = [System.Text.Encoding]::GetEncoding(28591)

$bytes = [System.IO.File]::ReadAllBytes($Path)

function Find-Bytes([byte[]]$hay, [byte[]]$needle, [int]$start) {
    $n = $needle.Length
    $limit = $hay.Length - $n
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

# ---------------------------------------------------------------- 1) 解压所有流
$contents = New-Object System.Collections.ArrayList
$pos = 0
$streams = 0
$inflated = 0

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
        $streams++
        $chunk = New-Object byte[] $len
        [Array]::Copy($bytes, $p, $chunk, 0, $len)
        try {
            $ms = New-Object System.IO.MemoryStream
            $ms.Write($chunk, 2, $chunk.Length - 2)
            $ms.Position = 0
            $ds = New-Object System.IO.Compression.DeflateStream($ms, [System.IO.Compression.CompressionMode]::Decompress)
            $outMs = New-Object System.IO.MemoryStream
            $ds.CopyTo($outMs)
            $ds.Dispose(); $ms.Dispose()
            $txt = $latin.GetString($outMs.ToArray())
            $outMs.Dispose()
            if ($txt -match '\bTj\b|\bTJ\b|\bTm\b') { [void]$contents.Add($txt) }
            $inflated++
        } catch { }
    }
    $pos = $en + 9
}
Write-Host ("  流对象 $streams 个,解压 $inflated 个,内容流 $($contents.Count) 个")

# ---------------------------------------------------------------- 2) 解析
$tokenRe = [regex]'\((?:\\.|[^\\()])*\)|<[0-9A-Fa-f\s]*>|\[|\]|[-+]?(?:\d+\.?\d*|\.\d+)|[A-Za-z''"*]+'

function Decode-Str([string]$tok) {
    if ($tok.Length -lt 2) { return '' }
    if ($tok[0] -eq '<') {
        $hex = $tok.Substring(1, $tok.Length - 2) -replace '[^0-9A-Fa-f]', ''
        $sb = New-Object System.Text.StringBuilder
        for ($k = 0; $k + 1 -lt $hex.Length; $k += 2) { [void]$sb.Append([char][Convert]::ToInt32($hex.Substring($k, 2), 16)) }
        return $sb.ToString()
    }
    $body = $tok.Substring(1, $tok.Length - 2)
    $sb2 = New-Object System.Text.StringBuilder
    $i = 0
    while ($i -lt $body.Length) {
        $c = $body[$i]
        if ($c -eq '\' -and $i + 1 -lt $body.Length) {
            $i++; $nx = $body[$i]
            switch ($nx) {
                'n' { [void]$sb2.Append("`n") }
                'r' { [void]$sb2.Append("`r") }
                't' { [void]$sb2.Append("`t") }
                '(' { [void]$sb2.Append('(') }
                ')' { [void]$sb2.Append(')') }
                '\' { [void]$sb2.Append('\') }
                default {
                    if ($nx -ge '0' -and $nx -le '7') {
                        $oct = ''
                        while ($i -lt $body.Length -and $body[$i] -ge '0' -and $body[$i] -le '7' -and $oct.Length -lt 3) { $oct += $body[$i]; $i++ }
                        $i--
                        [void]$sb2.Append([char][Convert]::ToInt32($oct, 8))
                    } else { [void]$sb2.Append($nx) }
                }
            }
        } else { [void]$sb2.Append($c) }
        $i++
    }
    return $sb2.ToString()
}

$outSb = New-Object System.Text.StringBuilder
$pageNo = 0

foreach ($content in $contents) {
    $pageNo++
    $lines = New-Object System.Collections.ArrayList
    $curY = [double]::NaN
    $curX = 0.0
    $lineParts = New-Object System.Collections.ArrayList
    $leading = 12.0
    $fontSize = 10.0

    $operands = New-Object System.Collections.ArrayList
    $inArray = $false
    $arrayItems = New-Object System.Collections.ArrayList

    foreach ($m in $tokenRe.Matches($content)) {
        $tok = $m.Value
        $c0 = $tok[0]

        if ($c0 -eq '(' -or $c0 -eq '<') {
            $v = Decode-Str $tok
            if ($inArray) { [void]$arrayItems.Add($v) } else { [void]$operands.Add($v) }
            continue
        }
        if ($tok -eq '[') { $inArray = $true; $arrayItems = New-Object System.Collections.ArrayList; continue }
        if ($tok -eq ']') { $inArray = $false; [void]$operands.Add(@{ arr = $arrayItems }); continue }
        if ($c0 -match '[-+0-9.]') {
            $num = 0.0
            [void][double]::TryParse($tok, [ref]$num)
            if ($inArray) { [void]$arrayItems.Add($num) } else { [void]$operands.Add($num) }
            continue
        }

        $last = $null
        if ($operands.Count -gt 0) { $last = $operands[$operands.Count - 1] }
        $flush = $false

        switch ($tok) {
            'Tm' {
                if ($operands.Count -ge 6) {
                    $ny = [double]$operands[$operands.Count - 1]
                    $nx = [double]$operands[$operands.Count - 2]
                    if (-not [double]::IsNaN($curY) -and [Math]::Abs($ny - $curY) -gt 1.5) { $flush = $true }
                    if ($flush -and $lineParts.Count -gt 0) { [void]$lines.Add(@{ y = $curY; parts = $lineParts }); $lineParts = New-Object System.Collections.ArrayList }
                    $curY = $ny; $curX = $nx
                }
            }
            'Td' {
                if ($operands.Count -ge 2) {
                    $ty = [double]$operands[$operands.Count - 1]
                    $tx = [double]$operands[$operands.Count - 2]
                    if ([Math]::Abs($ty) -gt 1.5) {
                        if ($lineParts.Count -gt 0) { [void]$lines.Add(@{ y = $curY; parts = $lineParts }); $lineParts = New-Object System.Collections.ArrayList }
                        $curY = $curY + $ty; $curX = 0.0
                    } else { $curX = $curX + $tx }
                }
            }
            'TD' {
                if ($operands.Count -ge 2) {
                    $ty = [double]$operands[$operands.Count - 1]
                    $leading = -$ty
                    if ($lineParts.Count -gt 0) { [void]$lines.Add(@{ y = $curY; parts = $lineParts }); $lineParts = New-Object System.Collections.ArrayList }
                    $curY = $curY + $ty; $curX = 0.0
                }
            }
            'T*' {
                if ($lineParts.Count -gt 0) { [void]$lines.Add(@{ y = $curY; parts = $lineParts }); $lineParts = New-Object System.Collections.ArrayList }
                $curY = $curY - $leading; $curX = 0.0
            }
            'Tj' {
                # 只接受字符串:数组包装是 hashtable,强转会漏出 "System.Collections.Hashtable"
                if ($last -is [string] -and $last.Length -gt 0) { [void]$lineParts.Add(@{ x = $curX; t = $last }) }
            }
            'TJ' {
                if ($last -is [hashtable]) {
                    # 关键:PDF 常把整行表格画成一个 TJ 数组,列间距靠**字距调整**实现,
                    # 每个单元格的 x 必须自己推进着算出来 —— 否则一张表会被当成
                    # 一个长字符串,列与列再也对不上(空客 ACAP 正是如此)。
                    $tx = $curX
                    foreach ($it in $last.arr) {
                        if ($it -is [string]) {
                            if ($it.Length -gt 0) {
                                [void]$lineParts.Add(@{ x = $tx; t = $it })
                                $tx += $it.Length * 0.5 * $fontSize   # 字宽按 0.5em 估算
                            }
                        } elseif ($it -is [double]) {
                            $tx += (-$it / 1000.0) * $fontSize
                        }
                    }
                }
            }
            'Tf' {
                if ($operands.Count -ge 1 -and $operands[$operands.Count - 1] -is [double]) {
                    $fontSize = [double]$operands[$operands.Count - 1]
                }
            }
            "'" {
                if ($lineParts.Count -gt 0) { [void]$lines.Add(@{ y = $curY; parts = $lineParts }); $lineParts = New-Object System.Collections.ArrayList }
                $curY = $curY - $leading
                if ($last -is [string]) { [void]$lineParts.Add(@{ x = $curX; t = $last }) }
            }
            '"' {
                if ($lineParts.Count -gt 0) { [void]$lines.Add(@{ y = $curY; parts = $lineParts }); $lineParts = New-Object System.Collections.ArrayList }
                $curY = $curY - $leading
                if ($last -is [string]) { [void]$lineParts.Add(@{ x = $curX; t = $last }) }
            }
        }
        $operands.Clear()
    }
    if ($lineParts.Count -gt 0) { [void]$lines.Add(@{ y = $curY; parts = $lineParts }) }

    # ---- 本内容流内按 y 分行、行内按 x 排序 ----
    if ($Coords) {
        # 坐标模式:输出 流号 <TAB> x <TAB> y <TAB> 文本。
        # 表格重建要靠坐标才能把"标签"和"数值"正确对应起来,
        # 纯文本会像 ACAP 那样把整张表打散成两团。
        foreach ($ln in $lines) {
            if ([double]::IsNaN($ln.y)) { continue }
            foreach ($pt in $ln.parts) {
                $t = ($pt.t -replace '\s+', ' ').Trim()
                if ($t.Length -gt 0) {
                    [void]$outSb.AppendLine((@($pageNo, [Math]::Round($pt.x, 2), [Math]::Round($ln.y, 2), $t) -join [char]9))
                }
            }
        }
    } else {
        $groups = @{}
        foreach ($ln in $lines) {
            if ([double]::IsNaN($ln.y)) { continue }
            $key = [string][Math]::Round($ln.y / 2.5)
            if (-not $groups.ContainsKey($key)) { $groups[$key] = @{ y = $ln.y; items = New-Object System.Collections.ArrayList } }
            foreach ($pt in $ln.parts) { [void]$groups[$key].items.Add($pt) }
        }
        [void]$outSb.AppendLine("===== 内容流 #$pageNo =====")
        foreach ($g in ($groups.Values | Sort-Object { -$_.y })) {
            $lineText = (($g.items | Sort-Object { $_.x }) | ForEach-Object { $_.t }) -join ''
            $lineText = ($lineText -replace '\s+', ' ').Trim()
            if ($lineText.Length -gt 0) { [void]$outSb.AppendLine($lineText) }
        }
    }
}

$result = $outSb.ToString()
[System.IO.File]::WriteAllText($OutFile, $result, (New-Object System.Text.UTF8Encoding($false)))
Write-Host ("  输出 $([Math]::Round($result.Length/1KB)) KB -> $OutFile")
