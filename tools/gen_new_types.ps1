# 生成 B767-300ER 与 BAe 146 的机型数据
# 数据来源:
#   .acf 气动几何与重量(acf/_m_empty、acf/_m_max、acf/_m_fuel_max_tot、acf/_Vne_kts、acf/_Mmo、acf/_Vso_kts、_engn/0/_thrust_max_limit)
#   767 FCOM:MLW 320 000 lb、MZFW 295 000 lb
#   BAe 146 手册:MLW 81 000 lb、MZFW 73 500 lb
# 缺项(襟翼 CLmax、刹车能量、VMCG/VMCA、气动系数、巡航)按本程序既有做法标定/估计,note 中注明
$ErrorActionPreference = 'Stop'
$enc = New-Object System.Text.UTF8Encoding($false)
$dir = 'D:\k\data\aircraft'

function Set-Attr([string]$xml, [string]$name, [string]$value) {
    $rx = [regex]('(<\w+[^>]*?\s' + $name + '=")[^"]*(")')
    if ($rx.IsMatch($xml)) { return $rx.Replace($xml, ('${1}' + $value + '${2}'), 1) }
    return $xml
}

$a = @(
  @{
    ident='B767-300ER'; name='Boeing 767-300ER'; family='Boeing 767'; icao='B763'
    engines=2; engine='PW4056'; cat='宽体干线'
    oew=91807; mtow=187334; mlw=145150; mzfw=133810; fuel=73028
    wing=283.3; span=47.57; mac=7.287; arm=24.18
    thrust=273600; lapse=0.55; flat=30
    vmo=360; mmo=0.86; vmcg=115; vmca=120; brake='7.50e8'; maxalt=43100; xwind=35
    toFlaps='<Flaps name="FLAPS 5"  clMax="2.02" cd0="0.0450" clGround="0.34" oswaldE="0.78" vfe="250" default="true" note="默认起飞构型" />
    <Flaps name="FLAPS 15" clMax="2.22" cd0="0.0580" clGround="0.45" oswaldE="0.75" vfe="215" />'
    ldFlaps='<Flaps name="FLAPS 25" clMax="2.30" cd0="0.0850" clGround="0.52" oswaldE="0.74" vfe="195" default="true" note="默认着陆构型" />
    <Flaps name="FLAPS 30" clMax="2.48" cd0="0.1030" clGround="0.58" oswaldE="0.72" vfe="175" />'
    mach=0.80; sfc=0.0585; roc=2400; rocW=160000; ceiling=43000; rocE=0.78
    descFF=2200; taxiFF=1100; apuFF=220; appFF=340; toFF=250
    src='X-Plane 763 机模 .acf(重量/燃油/限制/几何)+ 767 FCOM(MLW/MZFW)'
    note='双发宽体中远程客机。重量、燃油、使用限制取自机模 .acf 与 767 FCOM;襟翼 CLmax、刹车能量、VMCG/VMCA、气动系数为本程序标定值。非 AFM 数据。'
  },
  @{
    ident='BAe146-200'; name='BAe 146-200'; family='BAe 146'; icao='B462'
    engines=4; engine='ALF502R-5'; cat='支线客机'
    oew=22226; mtow=38102; mlw=36740; mzfw=33339; fuel=9362
    wing=77.3; span=26.34; mac=3.207; arm=12.98
    thrust=31000; lapse=0.55; flat=30
    vmo=300; mmo=0.70; vmcg=100; vmca=104; brake='2.20e8'; maxalt=35000; xwind=30
    toFlaps='<Flaps name="FLAP 18" clMax="2.05" cd0="0.0470" clGround="0.36" oswaldE="0.78" vfe="185" default="true" note="默认起飞构型" />
    <Flaps name="FLAP 24" clMax="2.25" cd0="0.0600" clGround="0.46" oswaldE="0.75" vfe="160" />'
    ldFlaps='<Flaps name="FLAP 33" clMax="2.35" cd0="0.0880" clGround="0.54" oswaldE="0.74" vfe="150" default="true" note="默认着陆构型" />
    <Flaps name="FLAP 42" clMax="2.55" cd0="0.1080" clGround="0.60" oswaldE="0.72" vfe="135" />'
    mach=0.68; sfc=0.0650; roc=2200; rocW=36000; ceiling=31000; rocE=0.76
    descFF=900; taxiFF=420; apuFF=90; appFF=120; toFF=85
    src='X-Plane BAe146 机模 .acf + 146 Professional 手册(MLW/MZFW)'
    note='四发支线客机(高上单翼、T 尾)。重量、燃油、使用限制取自机模 .acf 与手册;襟翼 CLmax、刹车能量、气动系数为本程序标定值。非 AFM 数据。'
  }
)

$template = [System.IO.File]::ReadAllText((Join-Path $dir 'A330-300.xml'), $enc)

foreach ($v in $a) {
    $t = $template
    foreach ($k in 'ident','name','family','icao','engine','dataSource') {
        $val = if ($k -eq 'dataSource') { $v.src } else { $v[$k] }
        $t = Set-Attr $t $k $val
    }
    $t = Set-Attr $t 'engines' ([string]$v.engines)
    $t = Set-Attr $t 'category' $v.cat
    $t = [regex]::Replace($t, '<Mass oew="[^"]*" mtow="[^"]*" mlw="[^"]*" mzfw="[^"]*" maxFuel="[^"]*" fuelDensity="[^"]*"',
        ('<Mass oew="{0}" mtow="{1}" mlw="{2}" mzfw="{3}" maxFuel="{4}" fuelDensity="0.785"' -f $v.oew,$v.mtow,$v.mlw,$v.mzfw,$v.fuel))
    $t = [regex]::Replace($t, '<Geometry wingArea="[^"]*" wingSpan="[^"]*"',
        ('<Geometry wingArea="{0}" wingSpan="{1}"' -f $v.wing,$v.span))
    $t = [regex]::Replace($t, '<Engine thrustSLS="[^"]*" lapseSlope="[^"]*" flatRatingC="[^"]*" hotDaySlope="[^"]*"',
        ('<Engine thrustSLS="{0}" lapseSlope="{1}" flatRatingC="{2}" hotDaySlope="0.010"' -f $v.thrust,$v.lapse,$v.flat))
    $t = [regex]::Replace($t, '<Limits vmo="[^"]*" mmo="[^"]*" vmcg="[^"]*" vmca="[^"]*" maxBrakeEnergyJ="[^"]*" maxAltFt="[^"]*" maxCrosswind="[^"]*"',
        ('<Limits vmo="{0}" mmo="{1}" vmcg="{2}" vmca="{3}" maxBrakeEnergyJ="{4}" maxAltFt="{5}" maxCrosswind="{6}"' -f $v.vmo,$v.mmo,$v.vmcg,$v.vmca,$v.brake,$v.maxalt,$v.xwind))
    # 襟翼组
    $t = [regex]::Replace($t, '(?s)(<Takeoff[^>]*>\s*).*?(\s*</Takeoff>)', ('$1' + $v.toFlaps + '$2'), 1)
    $t = [regex]::Replace($t, '(?s)(<Landing[^>]*>\s*).*?(\s*</Landing>)', ('$1' + $v.ldFlaps + '$2'), 1)
    # 巡航
    $t = Set-Attr $t 'mach' ([string]$v.mach)
    $t = Set-Attr $t 'sfc' ([string]$v.sfc)
    $t = Set-Attr $t 'climbRocSL' ([string]$v.roc)
    $t = Set-Attr $t 'climbRocRefWeight' ([string]$v.rocW)
    $t = Set-Attr $t 'climbCeilingFt' ([string]$v.ceiling)
    $t = Set-Attr $t 'climbRocExp' ([string]$v.rocE)
    $t = Set-Attr $t 'descentFuelFlow' ([string]$v.descFF)
    $t = Set-Attr $t 'taxiFuelFlow' ([string]$v.taxiFF)
    $t = Set-Attr $t 'apuFuelFlow' ([string]$v.apuFF)
    $t = Set-Attr $t 'approachFuel' ([string]$v.appFF)
    $t = Set-Attr $t 'takeoffFuel' ([string]$v.toFF)
    $t = Set-Attr $t 'maxAltFt' ([string]$v.maxalt)
    # 重心
    $t = [regex]::Replace($t, '\s*<Cg [^>]*/>', ("`r`n  <Cg macM=`"{0}`" tailArmM=`"{1}`" refPercent=`"25`" note=`"来自机模 .acf 气动几何推算`" />" -f $v.mac, $v.arm), 1)
    # Notes
    $t = [regex]::Replace($t, '(?s)<Notes>.*?</Notes>', ('<Notes>' + $v.note + '</Notes>'))
    [System.IO.File]::WriteAllText((Join-Path $dir ($v.ident + '.xml')), $t, $enc)
    Write-Host ("  生成 {0}  MTOW {1:N0}  MLW {2:N0}  MZFW {3:N0}  燃油 {4:N0} kg" -f $v.ident,$v.mtow,$v.mlw,$v.mzfw,$v.fuel)
}
