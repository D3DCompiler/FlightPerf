# 扫描机模手册,提取「规格 + 性能」表段
# Laminar 与部分第三方手册里有形如:
#   Max. Takeoff Weight ...... 174,000 lbs. / 79,000 kg.
#   Takeoff Distance ......... 8,700 ft. / 2,650 m.
$ErrorActionPreference = 'Continue'
$root = 'D:\steam\steamapps\common\X-Plane 12\Aircraft'
$out = 'D:\k\docs\来源\机模'

$pdfs = Get-ChildItem $root -Recurse -File -Filter '*.pdf' -ErrorAction SilentlyContinue |
        Where-Object { $_.Name -notmatch 'EULA|License|LICENSE|Checklist|术语|terms|Catalog|Kneeboard|Weapons' }

$hits = @()
foreach ($p in $pdfs) {
    $txt = Join-Path $out (($p.BaseName -replace '[^\w\-]','_') + '.txt')
    if (-not (Test-Path $txt)) {
        powershell -ExecutionPolicy Bypass -NoProfile -File 'D:\k\tools\pdftext.ps1' -Path $p.FullName -OutFile $txt 2>$null | Out-Null
    }
    if (-not (Test-Path $txt) -or (Get-Item $txt).Length -lt 2000) { continue }
    $m = Select-String -Path $txt -Pattern 'Max\. Takeoff Weight|Maximum Takeoff Weight|Takeoff Distance|Takeoff Distanc' -Encoding UTF8 | Select-Object -First 1
    if ($m) {
        $hits += [pscustomobject]@{ Pdf = $p.FullName.Substring($root.Length+1); Txt = $txt; Line = $m.LineNumber }
    }
}

"=== 含规格/性能表的手册 ==="
foreach ($h in $hits) { "  $($h.Pdf)   (行 $($h.Line))" }
""
foreach ($h in $hits) {
    "===== $([System.IO.Path]::GetFileName($h.Pdf)) ====="
    $t = Get-Content $h.Txt -Encoding UTF8
    $i = $h.Line - 1
    $t[[Math]::Max(0,$i-10)..([Math]::Min($t.Count-1,$i+14))] | ForEach-Object {
        if ($_.Trim()) { "    " + ($_ -replace '\s{2,}',' ') }
    }
    ""
}
