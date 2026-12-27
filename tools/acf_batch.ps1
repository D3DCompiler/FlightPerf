# 批量扫描 X-Plane 机模的 .acf,提取可用数据
# 输出每个机型的:几何(面积/翼展/MAC/平尾力臂)、质量、限制、发动机
$root = 'D:\steam\steamapps\common\X-Plane 12\Aircraft'
$FT = 0.3048
$ErrorActionPreference = 'Continue'

function Get-P([string]$f, [string]$key) {
    $h = Select-String -Path $f -Pattern ('^P ' + [regex]::Escape($key) + '\s+(\S+)') -ErrorAction SilentlyContinue | Select-Object -First 1
    if ($h) { return [double]::Parse($h.Matches[0].Groups[1].Value, [System.Globalization.CultureInfo]::InvariantCulture) }
    return $null
}

$targets = @(
    @{ Name = 'A300-600'; Dir = 'A300 PAX' }
    @{ Name = 'A300-600F'; Dir = 'A300 Cargo' }
    @{ Name = 'B757-200'; Dir = 'Boeing757-Full'; Acf = '757-200_xp12.acf' }
    @{ Name = 'B757-300'; Dir = 'Boeing757-Full'; Acf = '757-300_xp12.acf' }
    @{ Name = 'B767-300ER'; Dir = 'Boeing767GlobalPLUS'; Acf = '767-300ER_xp12.acf' }
    @{ Name = 'B767-200ER'; Dir = 'Boeing767GlobalPLUS'; Acf = '767-200ER_xp12.acf' }
    @{ Name = 'B777-200ER'; Dir = 'FlightFactor 777-(200ER)(300ER)(F)(EE) v2 Ultimate'; Acf = '777-200ER.acf' }
    @{ Name = 'B747-200'; Dir = 'Felis 747-200P V1.2.11.3' }
    @{ Name = 'MD-11'; Dir = 'Rotate-MD-11P' }
    @{ Name = 'CRJ-900'; Dir = 'DWSim_CRJ900_XP12_' }
    @{ Name = 'BAe 146'; Dir = 'JF12_BAe_146' }
    @{ Name = 'B737-200'; Dir = 'FlyJSim_732_TwinJet_V4.0.4 UNC' }
    @{ Name = 'E175'; Dir = 'Embraer E-Jets Family'; Acf = 'E175.acf' }
    @{ Name = 'B787-8'; Dir = 'Magknight787 Aviators XP12 - 1.11.8'; Acf = 'B788.acf' }
    @{ Name = 'CL650'; Dir = 'CL650' }
    @{ Name = 'A330-300(LR)'; Dir = 'Laminar Research\Airbus A330-300' }
)

"{0,-12} {1,9} {2,7} {3,8} {4,8} {5,9} {6,9} {7,7} {8,7} {9,8} {10,7}" -f `
  '机型','机翼面积','翼展','MAC','平尾力臂','m_empty','m_max','Vne','Mmo','Vso','推力(单)'
"-" * 120

foreach ($t in $targets) {
    $dir = Join-Path $root $t.Dir
    if (-not (Test-Path $dir)) { "{0,-12} 目录不存在" -f $t.Name; continue }
    $acf = if ($t.Acf) { Join-Path $dir $t.Acf } else {
        (Get-ChildItem $dir -Recurse -Filter '*.acf' -File -ErrorAction SilentlyContinue | Where-Object { $_.Name -notmatch '~$' } | Select-Object -First 1).FullName
    }
    if (-not $acf -or -not (Test-Path $acf)) { "{0,-12} 无 acf" -f $t.Name; continue }

    # ---- 机翼:把 dihedral<45 且索引<8 的段累加 ----
    $idx = Select-String -Path $acf -Pattern '^P _wing/(\d+)/_Croot' -AllMatches -ErrorAction SilentlyContinue |
        ForEach-Object { $_.Matches } | ForEach-Object { [int]$_.Groups[1].Value } | Sort-Object -Unique
    $segs = @()
    foreach ($i in $idx) {
        $cr = Get-P $acf "_wing/$i/_Croot"; $ct = Get-P $acf "_wing/$i/_Ctip"
        $semi = Get-P $acf "_wing/$i/_semilen_SEG"; $dih = Get-P $acf "_wing/$i/_dihed_design"
        $swp = Get-P $acf "_wing/$i/_sweep_design"; $z0 = Get-P $acf "_wing/$i/_geo_xyz/0,0,2"
        if ($null -eq $cr -or $null -eq $ct -or $null -eq $semi -or $null -eq $dih -or $null -eq $z0) { continue }
        $lam = if ($cr -gt 0) { $ct / $cr } else { 0 }
        $area = ($cr + $ct) / 2 * $semi
        $mac = (2/3) * $cr * (1 + $lam + $lam*$lam) / (1 + $lam)
        $yMac = $semi * ((1 + 2*$lam) / (3 * (1 + $lam)))
        $macLe = $z0 + $yMac * [Math]::Tan(($swp) * [Math]::PI / 180)
        $segs += [pscustomobject]@{ I=$i; Cr=$cr; Ct=$ct; Semi=$semi; Dih=$dih; Area=$area; Mac=$mac; MacLe=$macLe; Z0=$z0 }
    }
    $wing = $segs | Where-Object { $_.Dih -lt 45 -and $_.I -lt 8 } | Sort-Object I
    if (-not $wing) { "{0,-12} 无机翼几何" -f $t.Name; continue }
    $area1 = ($wing | Measure-Object Area -Sum).Sum
    $macW = ($wing | ForEach-Object { $_.Mac * $_.Area } | Measure-Object -Sum).Sum / $area1
    $macLeW = ($wing | ForEach-Object { $_.MacLe * $_.Area } | Measure-Object -Sum).Sum / $area1
    $acW = $macLeW + 0.25 * $macW
    $span = ($wing | ForEach-Object { $_.Semi } | Measure-Object -Sum).Sum

    # 平尾:非垂直、面积>50、站位最靠后
    $hs = $segs | Where-Object { $_.Dih -lt 45 -and $_.Area -gt 50 } | Sort-Object { -$_.Z0 } | Select-Object -First 1
    $arm = if ($hs) { ($hs.MacLe + 0.25 * $hs.Mac) - $acW } else { $null }

    $me = Get-P $acf 'acf/_m_empty'; $mm = Get-P $acf 'acf/_m_max'
    $vne = Get-P $acf 'acf/_Vne_kts'; $mmo = Get-P $acf 'acf/_Mmo'; $vso = Get-P $acf 'acf/_Vso_kts'
    $thr = Get-P $acf '_engn/0/_thrust_max_limit'

    "{0,-12} {1,9} {2,7} {3,8} {4,8} {5,9} {6,9} {7,7} {8,7} {9,8} {10,7}" -f `
      $t.Name,
      [Math]::Round($area1 * 2 * $FT * $FT, 1),
      [Math]::Round($span * $FT, 2),
      [Math]::Round($macW * $FT, 3),
      $(if ($arm) { [Math]::Round($arm * $FT, 2) } else { '?' }),
      $(if ($me) { [Math]::Round($me, 0) } else { '?' }),
      $(if ($mm) { [Math]::Round($mm, 0) } else { '?' }),
      $(if ($vne) { [Math]::Round($vne, 0) } else { '?' }),
      $(if ($mmo) { $mmo } else { '?' }),
      $(if ($vso) { [Math]::Round($vso, 0) } else { '?' }),
      $(if ($thr) { [Math]::Round($thr, 0) } else { '?' })
}
