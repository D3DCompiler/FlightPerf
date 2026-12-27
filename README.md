# FlightPerf · 主流民航机型起降性能计算

面向**飞行模拟**的起飞 / 降落 / 燃油航程性能计算软件。Windows 桌面程序(.NET Framework 4.8 + WPF),
内置 16 个机型族 / 25 种发动机配置的性能数据库,支持公制 / 英制切换与报告导出。

> ⚠️ 本软件基于**工程近似模型 + 公开数据标定**,用于飞行模拟与性能理解,**不得作为真实飞行运行依据**。

---

## 一、功能

### 1. 起飞性能
| 项目 | 说明 |
|---|---|
| V1 / VR / V2 | 平衡场长法求解 V1;V2 取 1.13 VSR(按发动机数量取 1.08 / 1.10)与 1.10 VMCA 的较大者,并受第二段爬升梯度约束 |
| VMCG / VMCA / VMBE | VMCG 按推力-密度比修正;VMBE 由刹车最大吸收能量反解,含坡度与温度修正 |
| 地面滑跑 / 抬前轮 / 空中段 | 地面段数值积分,空中段能量法闭合解(至 35 ft 或自定义障碍物高度) |
| 起飞距离 TOD | 分别给出**全发**与**单发失效后继续起飞**两种距离 |
| 加速停止距离 ASD | 全发加速至 V1 + 识别时间 + 刹车减速段 |
| 场地限重 | 求满足 TOD ≤ TODA 且 ASD ≤ ASDA 的最大起飞重量(二分求解) |
| 爬升梯度 | 第一段(起落架放下)与第二段(起落架收起)单发梯度,并与审定要求比较 |
| 输入项 | 重量、构型、标高、QNH、温度、**风(见下)**、TORA / TODA / ASDA、坡度、道面状态、**推力模式**、**自动刹车**、引气、防冰、APU 引气、反推 |

#### 自动刹车与中止起飞刹车

**着陆**可选该机型的全部自动刹车档位:

| 机型族 | 档位 |
|---|---|
| 空客(A320 / A321 / A330 / A350 / A380) | OFF · LO(1.7) · MED(2.5) · MAX(3.2) m/s² |
| 波音窄体(B737) | OFF · 1(1.3) · 2(1.8) · 3(2.5) · MAX(3.0) |
| 波音宽体(B747-8 / B777 / B787) | OFF · 1(1.0) · 2(1.5) · 3(2.0) · 4(2.5) · MAX(3.0) |

自动刹车不直接给刹车压力,而是以**整机减速率**为控制目标 —— 系统扣掉气动阻力与反推
已经提供的减速度,剩下的才由刹车补足,并受防滑系统限制(上界 μ·g)。
所以高速段刹车压力小,速度降下来才逐渐加大。

`OFF` 档是**人工最大刹车**,直接到防滑极限。干跑道上防滑极限约 3.9 m/s²,
比自动刹车最高档还高,因此 `OFF` 的距离最短 —— 这也是审定着陆距离的基准工况与默认值。

**中止起飞**可选三种刹车方式:

| 方式 | 说明 |
|---|---|
| RTO 自动刹车(MAX) | 推力手柄收回即施加最大刹车,系统反应最快。**审定加速停止距离的基准,默认** |
| 人工最大刹车 | 同样到达防滑极限,但多约 1 s 的操纵反应时间 |
| 减额刹车 | 按指定减速率刹车(非审定工况,用于对比研究) |

两种最大刹车方式结果都给出**刹车吸收能量**与占该机型刹车能量上限的百分比。
RTO 是刹车能量最严酷的工况,超过上限会明确提示需检查刹车温度。

#### 跑道距离怎么填

按**航图公布的四个距离**填(与 Jeppesen / Navigraph 航图一致):

| 输入项 | 默认 | 含义 |
|---|---|---|
| 跑道长度 TORA | 3000 | 起飞滑跑可用距离 |
| 可用起飞距离 TODA | = TORA | 公布值,限制起飞距离 |
| 可用加速停止距离 ASDA | = TORA | 公布值,限制加速停止距离 |
| 净空道 / 停止道 | 只读 | 由 TODA/ASDA 与 TORA 之差推算 |

绝大多数跑道 TODA = ASDA = TORA。这种情况下**只改跑道长度**,TODA/ASDA 会自动跟随,
不必重复输入;只有航图上确实印了不同的 TODA/ASDA 时才需要单独改。

> 净空道与停止道不是装饰:`TODA = TORA + 净空道` 放宽起飞距离要求,
> `ASDA = TORA + 停止道` 放宽加速停止要求,两者都直接抬高场地限重。
> 但哪一项有用取决于谁先卡住 —— 干跑道通常 TOD 先卡住,加停止道没有效果;
> 湿跑道或污染跑道上 ASD 才会成为限制项。
> **反推在低速段会收回**。约 80 kt 以下开始减小,40 kt 完全收起(FOD 风险且低速效率极低)。
> 这一点必须建模:否则反推会一直作用到飞机停止,在低自动刹车档位下甚至超过目标减速率,
> 把刹车完全盖住(表现为"刹车吸收能量 0 MJ")。收回速度可在 `data\aircraft\*.xml`
> 的 `<Reverse fullKt="80" zeroKt="40" />` 中按机型调整。
#### 起飞推力:TOGA 与 FLEX 灵活推力

| 模式 | 说明 |
|---|---|
| 全推力 TOGA | 按外界温度取额定推力 |
| 灵活推力 FLEX | 手工指定假定温度,按该温度降低发动机额定推力 |
| **自动灵活温度** | 在跑道、爬升、VMCG 与最小推力限制内**自动求解可用的最高假定温度** |

假定温度高于外界温度才产生推力削减;不超过平坦额定温度时推力与全推力相同。
自动模式给出解出的温度、推力削减百分比与**限制因素**(是哪一项约束卡住了温度)。
机型数据中的 `minThrustFraction`(默认 0.75)与 `maxFlexTempC`(默认 65 ℃)决定温度上限。

> 场地限重一律按**全推力**计算,这是取"最好情况";FLEX 是在该重量下进一步省推力。
#### 速度口径(重要)

界面输出的 **V1 / VR / V2 / VREF / VLS / VAPP / VMCG / VMBE 全部是指示空速(IAS)**,
即飞行员在空速表上读到的值、飞行手册上印的值。而升力、阻力、推力、滑跑与刹车距离
取决于真空速,程序内部会按标准可压流关系自动换算。

海平面两者几乎相等;高高原机场(海拔 3000 m 以上)差 20%~30%,必须区分。
例如 A320-214 在稻城亚丁(4411 m)的 V2 是指示空速 152 kt,对应真空速 189 kt,
而接地的实际地速也按真空速计,所以着陆距离会随标高明显增长。

`build\tests\FlightPerf.Tests.exe --plateau` 可输出 9 个高高原机场的检查报告。
#### 风输入(起飞与降落通用)

支持两种方式,可在界面中随时切换,**默认为自动解算**:

| 方式 | 输入 | 说明 |
|---|---|---|
| 跑道航向 + 风向风速(默认) | 跑道磁航向、风向、风速 | 自动解算顶风 / 尾风 / 侧风分量,分量框转为只读 |
| 直接输入分量 | 顶风分量、尾风分量 | 与原流程一致,适合已有风分量数据的场合 |

解算公式(均为**磁方位**,与 ATIS / 塔台报的风及跑道编号一致):

```
Δ    = 风向 − 跑道磁航向            规整到 (−180°, 180°]
顶风 = 风速 · cos Δ                 负值即为尾风
侧风 = 风速 · sin Δ                 正值表示右侧来风
```

界面同时给出风向与跑道的夹角、侧风来向(左/右),并在侧风超过该机型
**最大验证侧风**时给出告警。侧风只用于超限校验,不参与距离计算。

### 2. 降落性能
- **各襟翼构型 VREF 对照表**:同一重量下,全部着陆构型的 VSR / VREF / VLS / VFE 一次列出
- VREF = 1.23 × VSR(喷气机审定定义);VLS = 1.13 × VSR;VAPP = VREF + 风修正(自动 5–20 kt)
- 着陆距离分段:下滑几何段 + 拉平过渡段 + 刹车建立段 + 刹车减速段
- 审定系数:干跑道 ×1.67,湿跑道 ×1.92(= 1.67 × 1.15),污染跑道不放大但按污染摩擦系数实算
- 跑道限制最大着陆重量

### 3. 燃油 · 航程 · 续航
- 分段燃油明细:APU 地面 / 滑出 / 起飞 / 爬升 / 巡航 / 下降 / 进近着陆 / 滑入 / 航路备份 / 备降 / 最后储备
- 巡航段用布雷盖公式对重量做数值积分,升阻比随重量变化
- 爬升段按速度计划(250 kt → 爬升表速 → 爬升马赫)逐步积分
- 储备体系:航路备份百分比、备降场油量、最后储备(等待)时间、额外燃油
- **剩余时间**:等待续航时间、巡航续航时间、给定油量的最大航程
- 经济性:巡航升阻比、巡航耗油率、单位航程耗油、最佳巡航高度、抖振限制高度

### 4. 机型数据
- 16 个机型族 / 25 种发动机配置的完整性能参数、构型参数、使用限制
- 以 XML 明文展示,可直接在 `data\aircraft\` 中编辑覆盖

### 内置机型

界面上**机型与发动机分两级选择**:第一级选机型族,第二级选该族的发动机配置。

| 机型族 | 可选发动机(第二级) | 类别 |
|---|---|---|
| Airbus A319 | CFM56-5B6/2P · IAE V2524-A5 | 窄体干线 |
| Airbus A320 | CFM56-5B4/P · IAE V2527-A5 · **LEAP-1A26** · **PW1127G-JM** | 窄体干线(后两者为 A320neo) |
| Airbus A321 | CFM56-5B3/3 · IAE V2533-A5 · **LEAP-1A32** · **PW1133G-JM** | 窄体干线(后两者为 A321neo ACF) |
| Airbus A330-200 | CF6-80E1A3 · PW4168A · Trent 772B-60 | 宽体干线 |
| Airbus A330-300 | CF6-80E1A4 | 宽体干线 |
| Airbus A330-900 | Trent 7000-72 | 宽体干线 |
| Airbus A340 | Trent 556-61 ×4 | 宽体干线(四发) |
| Airbus A350 | Trent XWB-84 | 宽体干线 |
| Airbus A380 | Trent 970 ×4 | 宽体干线(四发) |
| Boeing 737 | CFM56-7B26 | 窄体干线 |
| Boeing 737 MAX | LEAP-1B27 | 窄体干线 |
| Boeing 747 | GEnx-2B67 ×4 | 宽体干线(四发) |
| Boeing 777 | GE90-115B | 宽体干线 |
| Boeing 787 | GEnx-1B76 | 宽体干线 |
| Boeing 767 | PW4056 | 宽体干线 |
| BAe 146 | ALF502R-5 ×4 | 支线客机 |

共 **16 个机型族 / 25 种发动机配置**。

> 同一族内不同发动机的差别体现在:额定推力、推力衰减斜率、平坦额定温度、
> 耗油率与爬升能力。机身、气动、重量与使用限制在同族内基本一致(neo 型另有机翼与重量差异)。
>

### 重量与燃油上限:按权威原始数据设定

以下字段取自官方原始文件,并逐机型写入 `dataSource`:

| 数据 | 来源 |
|---|---|
| MTOW / MLW / MZFW | EASA TCDS EASA.A.064(取该型号全部重量变体中的最大值) |
| 燃油容量 | EASA TCDS §9 Fluid Capacities,密度按该文件明写的 **0.8 kg/liter** |
| neo 机型重量 | Airbus 官方 ACAP(A319/A320/A321/A330/A340) |
| 发动机与推力 | EASA TCDS §5 Engines / 公开额定起飞推力 |

原始文件归档在 `docs\来源\`,可用 `tools\pdftext.ps1` 重新解析核对。

> **重心**:起飞与着陆页都有「重心位置 (%MAC)」输入。1g 失速速度按配平关系修正:
> 重心前移 → 平尾下压力增大 → 机翼负载增大 → 各 V 速升高
> (`ΔVs/Vs = −0.5·Δx_cg/l_h`)。平尾力臂 l_h 官方文件未公开,改由 X-Plane 高保真机模的气动几何推算,并用机翼 MAC 与 EASA TCDS 交叉校验(偏差 0.25 %),
> 详见 [docs\计算方法.md](docs/计算方法.md) 与 [docs\数据来源.md](docs/数据来源.md)。
> **注意**:TCDS 与 ACAP 里**没有** V1/VR/V2 与起飞/着陆距离 ——
> 这些只在飞机飞行手册(AFM)与空客性能软件里。本程序的这类数字是
> 物理模型计算并按公开参考点标定的结果,不是审定数据。

> 机型数据为公开资料工程近似,并经 `calibrate.ps1` 对公开性能数据做过标定
> (起飞距离 / V2 / VREF / 着陆距离 的比值均收敛到 1.00 附近),
> **不构成任何真实运行依据**。新增机型请用 `--calibrate` 复核。

---

## 二、快速开始

```powershell
# 构建(含运行离线测试)
powershell -ExecutionPolicy Bypass -File .\build.ps1 -Test

# 构建 + 打包分发(安装包 + 免安装包)
powershell -ExecutionPolicy Bypass -File .\build.ps1 -Test -Pack

# 构建并启动
powershell -ExecutionPolicy Bypass -File .\build.ps1 -Run

# 清理
powershell -ExecutionPolicy Bypass -File .\build.ps1 -Clean
```

产物:

```
dist\FlightPerf-Setup.exe          安装包(推荐)
dist\FlightPerf.zip                免安装包
build\app\FlightPerf.exe           主程序(含 data\aircraft\ 数据目录)
build\lib\FlightPerf.Core.dll      计算内核
build\tests\FlightPerf.Tests.exe   离线测试套件
build\server\FlightPerf-Server.exe 本机计算服务
build\plugin\FlightPerf.xpl        X-Plane 座舱面板插件
```

### 两种分发包

**`FlightPerf-Setup.exe`** —— 安装界面里有一个选项:

```
[ ] 同时安装 X-Plane 座舱插件
     X-Plane 12: [ D:\steam\steamapps\common\X-Plane 12 ]  [浏览...]
```

勾选后会同时把插件装到 `<X-Plane>\Resources\plugins\FlightPerf\`,卸载时一起删除。
不勾选就只装桌面程序。安装程序会按「保存的路径 → Steam 注册表 → 常见盘符」
自动找 X-Plane,找不到就手动选。

**`FlightPerf.zip`** —— 免安装,解压即用,结构:

```
FlightPerf.exe / FlightPerf.Core.dll / data\aircraft\   桌面版
FlightPerf.xpl                                          插件本体(单独一份)
X-Plane插件\                                             插件运行所需的配套文件
     FlightPerf-Server.exe / FlightPerf.Core.dll
     data\simspec.csv / web\index.html / 放置方法.txt
```

### 环境要求

只要 **Windows + .NET Framework 4.8**(Windows 10/11 自带)即可,**不需要**安装 Visual Studio、
.NET SDK、Node 或任何 NuGet 包。构建脚本会自动定位
`C:\Windows\Microsoft.NET\Framework64\v4.0.30319\MSBuild.exe` 并离线完成 XAML → BAML 编译。

> 语言级别锁定为 **C# 5**(随 .NET Framework 内置的 `csc.exe` 所支持的上限),
> 因此源码中不使用字符串插值、null 条件运算符、表达式体成员等语法。

---

## 三、项目结构

```
D:\k\
├─ build.ps1                      离线构建脚本(-Test / -Run / -Clean / -Pack)
├─ calibrate.ps1                  机型数据自动标定脚本
├─ README.md                      本文件
├─ tools\                         数据解析、论文目录回填与部署脚本
│  ├─ pdftext.ps1                 PDF 文本提取(离线)
│  ├─ pdfdraw.ps1                 PDF 页面渲染
│  ├─ acf_geom.ps1                .acf 机翼几何 -> MAC / 平尾力臂
│  ├─ acf_batch.ps1               批量 .acf 几何解析
│  ├─ afl_parse.ps1               .afl 手册解析
│  ├─ scan_specs.ps1              机模规格扫描
│  ├─ inventory_models.ps1        机模清单
│  ├─ eval_candidates.ps1         候选机型评估
│  ├─ extract_limits.ps1          公开限额提取
│  ├─ apply_real_limits.ps1       公开限额应用
│  ├─ gen_new_types.ps1           新机型数据生成
│  ├─ paper_toc.py                论文目录页码回填
│  ├─ check_encoding.ps1          文本编码检查
│  ├─ install_plugin.ps1          部署到 X-Plane
│  ├─ 使用说明.txt                随免安装包分发
│  └─ 插件放置方法.txt            插件安装说明
├─ src\                           源代码
│  ├─ FlightPerf.Core\            计算内核(纯 .NET 类库,不依赖 WPF)
│  │  ├─ Const.cs                 物理常数与单位换算常数
│  │  ├─ MathUtil.cs              插值 / 二分 / 黄金分割 / 格式化
│  │  ├─ Atmosphere.cs            ISA 标准大气、气压高度、密度高度
│  │  ├─ Airspeed.cs              指示空速 <-> 真空速
│  │  ├─ Wind.cs                  风三角解算(跑道航向 + 风向 -> 顶风/侧风分量)
│  │  ├─ UnitProfile.cs           公制 / 英制显示单位方案
│  │  ├─ Aero.cs                  推力模型、失速速度、地面段积分、爬升梯度
│  │  ├─ Aircraft.cs              机型数据模型
│  │  ├─ AircraftLibrary.cs       机型库装配(内嵌资源 + 外部目录覆盖)
│  │  ├─ CgEffect.cs              重心 -> 失速速度修正(工程模型)
│  │  ├─ Autobrake.cs             自动刹车档位与控制律
│  │  ├─ TakeoffPerformance.cs    起飞性能
│  │  ├─ LandingPerformance.cs    降落性能
│  │  ├─ FuelPlanning.cs          燃油 / 航程 / 续航 + 成本指数
│  │  ├─ ReportFile.cs            结果导出
│  │  ├─ XPlaneAcf.cs             X-Plane 机模 .acf 解析
│  │  └─ SimSpec.cs               机模手册规格覆盖与距离标定
│  ├─ FlightPerf.App\             WPF 界面
│  │  ├─ Theme.xaml               深色主题(含 ComboBox / TabControl 等完整模板)
│  │  ├─ MainWindow.xaml          机型/发动机两级选择、单位切换、选项卡
│  │  ├─ Views\                   四个模块视图与报告导出
│  │  ├─ ViewModels\              视图模型(输入以显示单位保存,计算前换算 SI)
│  │  └─ Converters\              数值输入双向转换器
│  ├─ FlightPerf.Server\          本机 HTTP 服务(供座舱面板与网页调用)
│  │  ├─ Program.cs               极简 HTTP + 计算接口
│  │  └─ web\index.html           网页版界面
│  ├─ FlightPerf.Plugin\          X-Plane 插件(XPLM 自绘面板)
│  ├─ FlightPerf.Resources\       共享资源(simspec.csv)
│  └─ FlightPerf.Setup\           安装程序
├─ data\aircraft\*.xml            25 个机型数据
├─ third\                         第三方资源
│  ├─ SDK\                        X-Plane SDK(仅插件构建用)
│  ├─ avitab-master\              AviTab 参考源码
│  ├─ avitab.tar.gz               AviTab 归档
│  └─ XPSDK430.zip                X-Plane SDK 归档
└─ dist\                          FlightPerf-Setup.exe / FlightPerf.zip
```

## 四、机型数据格式

```xml
<Aircraft ident="A320-214" name="Airbus A320-214" manufacturer="Airbus"
          icao="A320" category="窄体干线" engine="CFM56-5B4/P" engines="2">
  <Mass oew="42600" mtow="77000" mlw="66000" mzfw="61000"
        maxFuel="18729" fuelDensity="0.785" />
  <Geometry wingArea="122.6" wingSpan="34.10" />
  <Aero cd0Clean="0.019558" oswaldE="0.85" clMaxClean="1.52" clMaxCruise="0.65" />
  <Engine thrustSLS="117900" lapseSlope="0.55" flatRatingC="30" hotDaySlope="0.010"
          bleedPenaltyPct="0.030" antiIcePenaltyPct="0.010" />
  <Limits vmo="350" mmo="0.82" vmcg="108" vmca="112"
          maxBrakeEnergyJ="2.55e8" maxAltFt="39800" maxCrosswind="35" />
  <Takeoff rotationTime="3.0" vlofOverVr="1.05" groundRollFactor="1.3898"
           airDistanceFactor="1.3898" spoolDownTime="2.0"
           brakeMuDry="0.40" brakeMuWet="0.25" brakeMuContaminated="0.12">
    <Flaps name="CONF 1+F" clMax="2.08" cd0="0.0475" clGround="0.35"
           oswaldE="0.78" vfe="215" default="true" />
    ...
  </Takeoff>
  <Landing vrefOverVsr="1.23" groundRollFactor="1.3027" touchdownOverVref="0.99"
           brakeTransition="2.0" spoilerLiftDump="0.85">
    <Flaps name="CONF FULL" clMax="2.60" cd0="0.1050" clGround="0.58"
           oswaldE="0.72" vfe="177" default="true" />
  </Landing>
  <Cruise mach="0.78" initialAltFt="35000" cd0Factor="1.10" sfc="0.0605"
          climbIas="290" climbMach="0.78" climbRocSL="2900" climbRocRefWeight="65500"
          climbCeilingFt="42000" climbRocExp="0.74" climbSfcFactor="1.06"
          descentIas="290" descentMach="0.78" descentRate="2200" descentFuelFlow="1100"
          holdFuelFlow="0" holdIas="220" holdAltFt="1500"
          taxiFuelFlow="700" apuFuelFlow="110" approachFuel="180" takeoffFuel="120" />
  <Notes>...</Notes>
</Aircraft>
```

**增加新机型**:在 `data\aircraft\` 下新增一个 XML,运行 `build.ps1` 即可。
数据会同时**内嵌进 `FlightPerf.Core.dll`** 并复制到 `build\app\data\aircraft\`;
运行时外部目录优先,因此改数据不必重新编译。

---

## 五、自动标定

模型中的物理量(推力衰减、阻力极曲线、刹车摩擦、爬升率)都来自公开资料,但存在系统性偏差。
`calibrate.ps1` 以公开性能数据为靶值,反解每型机的校准系数,写入 XML:

```powershell
powershell -ExecutionPolicy Bypass -File .\calibrate.ps1 -Iterations 4
```

反解的三个自由度:

| 校准系数 | 靶值 | 效果 |
|---|---|---|
| `Aero/@cd0Clean` | 公开巡航耗油率 | 让巡航升阻比与单位航程耗油回到真实量级 |
| `Takeoff/@groundRollFactor`、`airDistanceFactor` | 公开起飞距离(MTOW / 海平面 / ISA) | 对齐起飞距离 |
| `Landing/@groundRollFactor` | 公开审定着陆距离(MLW / 海平面 / ISA / 干跑道) | 对齐着陆距离 |

标定后 `FlightPerf.Tests.exe --calibrate` 输出的比值:

```
  平均比值:  TOD 1.000   V2 1.043   VREF 1.003   着陆距离 1.000
```

辅助命令:

```powershell
build\tests\FlightPerf.Tests.exe --calibrate   # 模型输出 vs 公开参考值
build\tests\FlightPerf.Tests.exe --retune      # 反解应写入 XML 的校准系数
build\tests\FlightPerf.Tests.exe --verbose     # 逐条打印测试
build\tests\FlightPerf.Tests.exe --plateau     # 高高原机场检查报告
```

---

## 六、测试

```powershell
build\tests\FlightPerf.Tests.exe
```

**1087 项断言**,覆盖:

- **单位换算**:英尺/米、磅/千克、节/米每秒、海里、温度仿射变换、往返一致性、燃油体积
- **指示空速/真空速换算**:海平面严格相等、高空 TAS>CAS、往返一致、高原速度比、马赫数互换
- **高高原机场**:V 速度以指示空速给出且与标高无关、VREF 与标高无关、着陆距离随标高增加、跑道限重随标高下降、爬升梯度不足被检出、起飞距离显著增长
- **灵活推力**:指定温度削减推力、平坦额定区推力不变、温度越高距离越长、低于外界温度退回全推力、上限受最小推力约束、FLEX 降低 VMCG、自动模式满足全部约束、跑道越长温度越高、全推力不可行时退回 TOGA
- **报告导出路径**:目录可写性实测、候选目录回退、时间戳文件名、UTF-8 BOM、不可写路径抛异常交界面处理
- **反推低速收回**:反推有效系数在 80 kt 以下线性收回、40 kt 完全收起;启用反推时各机型各档位刹车仍有效参与(回归守卫)、反推分担刹车能量
- **自动刹车**:各机型档位正确加载、第 0 档恒为人工最大刹车、档位越低着陆距离越长、污染跑道上受防滑限制、刹车能量随重量增加、中止起飞三种刹车方式的 ASD 与能量对比
- **公布距离**:TODA = TORA + 净空道、ASDA = TORA + 停止道 确实进入计算、净空道抬高限重、污染跑道上停止道才起作用(ASD 成为限制项)、推算出的净空道/停止道正确
- **风分量解算**:正对跑道/反向/正侧风/45° 斜风、跨 360° 方位规整、零风速、
  跑道编号与磁航向互换、侧风超限告警、侧风不影响距离、自动分量与手工分量结果等价
- **标准大气**:海平面与对流层顶的温压密、气压高度/密度高度反解、QNH 与场面气压、ISA 偏差
- **机型数据库**:10 个机型的关键字段合法性、审定 V2 系数、构型查找
- **失速与 VREF**:VREF = 1.23 VSR、随重量单调递增、各构型差异、全机型量级校验
- **起飞性能**:V1 ≤ VR < V2、V2/VSR 审定余度、温度/标高/风/坡度/道面/减推力/引气的**方向性影响**、
  场地限重、平衡 V1 收敛、全机型量级校验、非法输入拒绝
- **降落性能**:干/湿/污染距离递增、审定系数、重量与速度关系、坡道影响、跑道限重
- **燃油航程**:分段之和 = 航程燃油、燃油随航程单调、备用油量构成、剩余油量与续航、油量不足检出、
  最佳高度、高度不可达检出、全机型单位航程耗油量级

---

## 七、已知限制

1. **不是适航审定软件**。模型为工程近似,标定后与公开数据比值约 1.00,但单点误差仍可能有 ±10% 量级。
2. **未建模的项**:侧风修正、非对称推力配平、起落架/襟翼收放时序对轨迹的精细影响、
   自动刹车档位、反推的适航取证规则差异、结冰道面的分区摩擦系数。
3. **V1 只按平衡场长法求解**,不包含"改进爬升""降低 V1"等营运人优化策略。
4. **污染跑道**只能按单一摩擦系数近似,真实运行需按分区测量值查表。
5. **机型数据**为公开资料工程近似,起飞/着陆襟翼构型的 CLmax / CD0 属于反解得到的等效值,
   不完全对应风洞或飞行试验数据。
6. **燃油模型**的巡航段使用固定高度;分段爬升(step climb)只在"最佳巡航高度"中给出建议值,未自动执行。

---

## 八、参考资料

- ICAO 标准大气(ISO 2533)
- CS-25 / FAR-25 第 25.105–25.125 条(起飞与着陆性能)
- CS-25.107(V 速度)、25.109(加速停止)、25.111(起飞航迹)、25.121(爬升梯度)、25.125(着陆)
- 各机型厂家公开机场规划文件(Airplane Characteristics for Airport Planning)
- EASA / FAA 型号合格证数据单(TCDS)
## 九、在 X-Plane 座舱内使用(自绘面板)

FlightPerf 有一个自己的 X-Plane 插件,入口在 **Plugins 菜单**,不依赖 AviTab 或任何浏览器。

- 打开:X-Plane 菜单 **Plugins → FlightPerf → 打开计算面板**
- 快捷键:命令 `FlightPerf/toggle_panel`,可在 设置 → 键盘 里绑定
- 面板里有 起飞 / 降落 两个页签,参数可以直接点 `<` `>` 调整,也可以按
  **读模拟器** 自动填入当前重量、标高、温度、气压与风
- 计算由本机服务完成,服务用 `FlightPerf.Core.dll`,与桌面版同一份代码

安装/更新:`powershell -ExecutionPolicy Bypass -File tools\install_plugin.ps1`