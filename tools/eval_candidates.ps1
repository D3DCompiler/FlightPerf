# 评估每个候选机型的数据完整性,给出"可添加 / 放弃"结论
# 判据:起降性能计算必需的一组字段,缺任何一项都算不完整
$root = 'D:\steam\steamapps\common\X-Plane 12\Aircraft'
$ErrorActionPreference = 'Continue'

function Get-P([string]$f, [string]$key) {
    $h = Select-String -Path $f -Pattern ('^P ' + [regex]::Escape($key) + '\s+(\S+)') -ErrorAction SilentlyContinue | Select-Object -First 1
    if ($h) { return [double]::Parse($h.Matches[0].Groups[1].Value, [System.Globalization.CultureInfo]::InvariantCulture) }
    return $null
}

# 已从 FCOM / 手册确认到 MLW 与 MZFW 的机型(其余暂缺)
$weightDocs = @{
    'B767-300ER' = @{ MLW = 145150; MZFW = 133810; src = '763 FCOM' }
}

$targets = @(
    @{ Name='A300-600';      Dir='A300 PAX' }
    @{ Name='B757-200';      Dir='Boeing757-Full'; Acf='757-200_xp12.acf' }
    @{ Name='B757-300';      Dir='Boeing757-Full'; Acf='757-300_xp12.acf' }
    @{ Name='B767-300ER';    Dir='Boeing767GlobalPLUS'; Acf='767-300ER_xp12.acf' }
    @{ Name='MD-11';         Dir='Rotate-MD-11P' }
    @{ Name='CRJ-900';       Dir='DWSim_CRJ900_XP12_' }
    @{ Name='E175';          Dir='Embraer E-Jets Family'; Acf='E175.acf' }
    @{ Name='B737-200';      Dir='FlyJSim_732_TwinJet_V4.0.4 UNC' }
    @{ Name='B787-8';        Dir='Magknight787 Aviators XP12 - 1.11.8'; Acf='B788.acf' }
    @{ Name='BAe 146';       Dir='JF12_BAe_146' }
    @{ Name='B777-200ER';    Dir='FlightFactor 777-(200ER)(300ER)(F)(EE) v2 Ultimate'; Acf='777-200ER.acf' }
    @{ Name='B747-200';      Dir='Felis 747-200P V1.2.11.3' }
    @{ Name='CL650';         Dir='CL650' }
)

"{0,-12} {1,6} {2,7} {3,7} {4,7} {5,7} {6,6} {7,6} {8,7} {9,6} {10}" -f `
  '机型','OEW','MTOW','MLW','MZFW','maxFuel','Vne','Vso','推力','几何','结论'
"-" * 108

foreach ($t in $targets) {
    $dir = Join-Path $root $t.Dir
    $acf = if ($t.Acf) { Join-Path $dir $t.Acf } else {
        (Get-ChildItem $dir -Recurse -Filter '*.acf' -File -ErrorAction SilentlyContinue | Where-Object { $_.Name -notmatch '~$' } | Select-Object -First 1).FullName
    }
    if (-not $acf -or -not (Test-Path $acf)) { "{0,-12} 无 acf" -f $t.Name; continue }

    $LB = 0.45359237
    $oew = Get-P $acf 'acf/_m_empty'
    $mtow = Get-P $acf 'acf/_m_max'
    $fuel = Get-P $acf 'acf/_m_fuel_max_tot'
    $vne = Get-P $acf 'acf/_Vne_kts'
    $vso = Get-P $acf 'acf/_Vso_kts'
    $thr = Get-P $acf '_engn/0/_thrust_max_limit'
    $hasGeom = (Select-String -Path $acf -Pattern '^P _wing/0/_Croot' -ErrorAction SilentlyContinue | Measure-Object).Count -gt 0

    $w = $weightDocs[$t.Name]
    $mlw = if ($w) { $w.MLW } else { $null }
    $mzfw = if ($w) { $w.MZFW } else { $null }

    # 结论判定
    $missing = @()
    if ($null -eq $mlw) { $missing += 'MLW' }
    if ($null -eq $mzfw) { $missing += 'MZFW' }
    if (-not $hasGeom) { $missing += '几何' }
    $verdict = if ($missing.Count -eq 0) { '可添加' } else { '放弃:' + ($missing -join '/') }

    "{0,-12} {1,6} {2,7} {3,7} {4,7} {5,7} {6,6} {7,6} {8,7} {9,6} {10}" -f `
      $t.Name,
      $(if ($oew) { [Math]::Round($oew * $LB, 0) } else { '?' }),
      $(if ($mtow) { [Math]::Round($mtow * $LB, 0) } else { '?' }),
      $(if ($mlw) { $mlw } else { '?' }),
      $(if ($mzfw) { $mzfw } else { '?' }),
      $(if ($fuel) { [Math]::Round($fuel * $LB, 0) } else { '?' }),
      $(if ($vne) { [Math]::Round($vne, 0) } else { '?' }),
      $(if ($vso) { [Math]::Round($vso, 0) } else { '?' }),
      $(if ($thr) { [Math]::Round($thr * 4.44822 / 1000, 0) } else { '?' }),
      $(if ($hasGeom) { 'Y' } else { '-' }),
      $verdict
}
