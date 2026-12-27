# 清点 X-Plane 机模目录:每个机型能解析出什么
$root = 'D:\steam\steamapps\common\X-Plane 12\Aircraft'
$ErrorActionPreference = 'Continue'

# 已有 14 个机型族,对应的机模目录名(用于判断"已在库内")
$have = @('A319','A320','A321','A330','A340','A350','A380','737','747','777','787')

$rows = @()
foreach ($dir in (Get-ChildItem $root -Directory -ErrorAction SilentlyContinue)) {
    $acfs = Get-ChildItem $dir.FullName -Recurse -Filter '*.acf' -File -ErrorAction SilentlyContinue |
            Where-Object { $_.Name -notmatch '~$' }
    if (-not $acfs) { continue }
    $pdfs = Get-ChildItem $dir.FullName -Recurse -Filter '*.pdf' -File -ErrorAction SilentlyContinue
    $txts = Get-ChildItem $dir.FullName -Recurse -Include '*.txt','*.csv' -File -ErrorAction SilentlyContinue |
            Where-Object { $_.Length -gt 2000 }

    # 探测 acf 里有哪些关键几何/发动机键
    $a = $acfs | Select-Object -First 1
    $hasWing  = (Select-String -Path $a.FullName -Pattern '^P _wing/0/_Croot' -ErrorAction SilentlyContinue | Measure-Object).Count -gt 0
    $hasEng   = (Select-String -Path $a.FullName -Pattern '^P _engn/0/_' -ErrorAction SilentlyContinue | Measure-Object).Count -gt 0
    $hasMass  = (Select-String -Path $a.FullName -Pattern '^P _[A-Za-z_]*m_empty' -ErrorAction SilentlyContinue | Measure-Object).Count -gt 0
    $hasFlap  = (Select-String -Path $a.FullName -Pattern '^P _wing/0/_flap1' -ErrorAction SilentlyContinue | Measure-Object).Count -gt 0

    $rows += [pscustomobject]@{
        Dir = $dir.Name
        AcfCount = $acfs.Count
        AcfNames = (($acfs | Select-Object -ExpandProperty Name) -join ', ')
        Pdfs = $pdfs.Count
        PdfNames = (($pdfs | Select-Object -ExpandProperty Name) -join ', ')
        Wing = $hasWing; Eng = $hasEng; Mass = $hasMass; Flap = $hasFlap
        Airfoils = (Test-Path (Join-Path $dir.FullName 'airfoils'))
    }
}

"{0,-42} {1,4} {2,5} {3,5} {4,5} {5,5} {6,5} {7}" -f '目录','acf','PDF','机翼','发动机','质量','襟翼','叶型'
"-" * 110
foreach ($r in ($rows | Sort-Object Dir)) {
    "{0,-42} {1,4} {2,5} {3,5} {4,5} {5,5} {6,5} {7}" -f `
      $r.Dir.Substring(0,[Math]::Min(40,$r.Dir.Length)), $r.AcfCount, $r.Pdfs,
      $(if($r.Wing){'Y'}else{'-'}), $(if($r.Eng){'Y'}else{'-'}),
      $(if($r.Mass){'Y'}else{'-'}), $(if($r.Flap){'Y'}else{'-'}),
      $(if($r.Airfoils){'Y'}else{'-'})
}
""
"=== 有 PDF 手册的机型(可从中取重量/燃油)==="
foreach ($r in ($rows | Where-Object { $_.Pdfs -gt 0 } | Sort-Object Dir)) {
    "  $($r.Dir)"
    foreach ($n in ($r.PdfNames -split ', ')) { "      $n" }
}
