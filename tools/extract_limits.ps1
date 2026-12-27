# 从 EASA TCDS 文本里抽取每个型号的「审定最大重量」
#
# 思路:TCDS 的重量表是"型号表头 + 若干重量行"的结构,
# 每个型号下面列出该型号所有重量变体(WV)的值。
# 我们只需要**每行的最大值** —— 那就是该型号的审定上限,
# 不需要把数值对应到具体 WV,因而不受列对齐的影响。
$ErrorActionPreference = 'Stop'
$enc = New-Object System.Text.UTF8Encoding($false)

$src = 'D:\k\docs\来源\TCDS_A.064_Iss12_文本.txt'
$lines = Get-Content $src -Encoding UTF8

# 型号表头:A319-11x / A321-2xx 等,允许 "/" 连接多个
$reHeader = '^\s*(A3(?:18|19|20|21)\s*-\s*\d{3}(?:\s*/\s*A3(?:18|19|20|21)\s*-\s*\d{3})*)\s*$'
$reRow = '^\s*(Max\.?\s+(?:Ramp|Take-off|Landing|Zero\s+Fuel)\s+Weight)\s+([\d\s]{5,90})\s*$'

$rows = New-Object System.Collections.ArrayList
$curModel = $null
for ($i = 0; $i -lt $lines.Count; $i++) {
    $ln = $lines[$i]
    $mh = [regex]::Match($ln, $reHeader, 'IgnoreCase')
    if ($mh.Success) { $curModel = ($mh.Groups[1].Value -replace '\s', ''); continue }

    $mr = [regex]::Match($ln, $reRow, 'IgnoreCase')
    if ($mr.Success -and $curModel) {
        $kind = ($mr.Groups[1].Value -replace '\s+', ' ')
        # 千位分隔也是空格("73 500"),所以不能按空格切分。
        # 规则:一个数 = 1~3 位数字 + 若干组"空格 + 恰好 3 位数字"。
        $nums = [regex]::Matches($mr.Groups[2].Value, '\d{1,3}(?:\s\d{3})*') |
                ForEach-Object { [int](($_.Value -replace '\s', '')) } |
                Where-Object { $_ -ge 20000 -and $_ -le 600000 }   # 排除残余噪声
        if ($nums.Count -gt 0) {
            [void]$rows.Add([pscustomobject]@{
                Model = $curModel
                Kind  = $kind
                Max   = ($nums | Measure-Object -Maximum).Maximum
                Count = $nums.Count
                Line  = $i + 1
            })
        }
    }
}

Write-Host "`n=== 从 TCDS 抽出的审定上限(每型号取该行最大值)==="
$byModel = $rows | Group-Object Model
foreach ($g in ($byModel | Sort-Object Name)) {
    Write-Host ("`n  {0}" -f $g.Name)
    foreach ($r in ($g.Group | Sort-Object Kind)) {
        Write-Host ("      {0,-24} {1,10:N0} kg   (该行 {2} 个变体值)" -f $r.Kind, $r.Max, $r.Count)
    }
}

# 汇总成机器可读格式,便于直接写进 XML
$out = 'D:\k\docs\来源\TCDS_审定上限.txt'
$sb = New-Object System.Text.StringBuilder
[void]$sb.AppendLine('# 来源:EASA TCDS EASA.A.064 Issue 12 (2013-09-12)')
[void]$sb.AppendLine('# 数值 = 该型号所有重量变体中的最大值(审定上限)')
foreach ($g in ($byModel | Sort-Object Name)) {
    foreach ($r in ($g.Group | Sort-Object Kind)) {
        [void]$sb.AppendLine(('{0}|{1}|{2}' -f $g.Name, $r.Kind, $r.Max))
    }
}
[System.IO.File]::WriteAllText($out, $sb.ToString(), $enc)
Write-Host "`n  已写出 $out"
