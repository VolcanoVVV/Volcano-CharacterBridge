# 从一份模型到可安装的角色

[交接首页](../README.md) · [AI 执行书](AI.md) · [20 个角色和历史工程](案例.md) · [开工卡](制作卡.md) · [画风开发](../shaders/README.md)

先确定手里有什么。**原始模型、已导出的项目、Unity 成品恢复工程、玩家安装包**保留的信息不同。选错入口可能丢掉原始权重、表情或专属材质。

| 手中输入 | 开始位置 | 这条路的终点 |
|---|---|---|
| 还没有素材，想确认环境 | 下方「几何试件」 | 可复查的无美术依赖 ZIP 与离线注册记录 |
| 有权使用的 MMD / PMX | 本页步骤一至六 | 一名新角色的展示包、四件宿主、注册数据、可安装 ZIP |
| Blender 自制、FBX、VRM、glTF 等 | 先做下方「自制模型交接」 | 导出 PMX 后接同一条验证链，或自己维护格式适配器 |
| 已有带配方的角色工程 | 下方「已有工程」 | 在副本上改映射、材料、动作或专属代码，重新回读 |
| 收到五代可编辑恢复工程 | [Studio 手册](../../RolePacks/Migration5/Studio/README.md) | 选角检查、原比例卡片、资源目录。需另行组装客户端和扩展 |
| 要重现整批 4.1 迁移 | [迁移复现](../../RolePacks/Migration5/README.md) | 需要作者保留的输入、原始摘要和先行包，公开 Git 单独无法重建这批素材 |
| 只有玩家 ZIP | [安装和回退](../qa/README.md) | 可检查清单和成品。没有原网格、源图或授权时，不承诺能还原原始创作工程 |

## 几何试件，先把环境跑通

用 Windows x64、PowerShell 7、Python 3.10+、Blender、Unity 6000.5.7f1（Windows D3D11）。实测使用 Python 3.13 与 Blender 5.3。注册检查另需 .NET 10 SDK 和已有 5.0 IL2CPP interop 的本机测试环境。以下命令从 **5.0 仓库根**执行。环境变量填本机路径，不向仓库写入个人路径。

```powershell
# CB_BLENDER 指向 blender.exe，CB_UNITY 指向 Unity.exe
# 可选的 CB_GAME 指向含 SPT_Runtime 与 BepInEx 的 5.0 根目录
$project = Join-Path $env:TEMP ("CB-Probe-" + [guid]::NewGuid().ToString('N').Substring(0,8))
pwsh -NoProfile -File ./docs/examples/Invoke-Probe.ps1 -Destination $project
if ($LASTEXITCODE) { throw "检查 $project 下保留的记录" }
```

若要一起做离线注册，在**首次**命令末尾加 `-Registration`，或为下次运行选新目录。示例只使用 SDK 关节表生成方块，构造 52 关节、1,248 顶点、624 三角形、一槽材质的 `Probe01`。没有真人素材、表情、物理、音频或动作。它会调用真正的扫描、转换、两次独立 Unity 进程、归档检查，成功末行包含 `PROBE PASS`。**无需把试件装进游戏**。保留失败现场，日志与工程在目标目录。若只有导出的 Studio 工程，先取得含 `SDK/Author` 和 `SDK/Tools` 的可核验源码。

想先了解可选本地插件时，另开空目录跑[可拆卸角色扩展示例](../architecture/界限.md)。它和基础 PMX 试件分别验证两条路径。普通角色没有专属代码也能制作。

## 一　收件与选配

1. 记录来源、作者、原文件摘要、许可与允许发布范围。保留压缩包、原路径、贴图、说明原件。使用隔离的制作目录，未经审查的编辑器脚本不要在 Unity 中打开。多份外观、衣装或不同拓扑分别登记。
2. 分配稳定 ID，2 至 30 位 ASCII 字母与数字，首位字母，不使用 `actions` 或 `characterbridge`，避免仅大小写不同。`namespace` 以小写字母开头，共 3 至 65 位小写字母、数字或点。数据库记录前缀来自命名空间和小写 ID。改显示名用 `label`，切勿为改名重建注册身份。
3. 用[制作卡](制作卡.md)记录要保留的部件、目标场景和作者取舍。建议先让干态、静止、持枪与宿主回退可用。对照[选配表](AI.md)再选眨眼、眼球微动、语音、发饰、换装、雨水、面部阴影、特效和动作。保留已有设定，新增效果先确认成本和对照方法。
4. 锁定一套 SDK 与角色输入。只从受信任检出和清单创建副本。一名角色一个干净目录，别从成品、旧项目或 Research 复制核心。`new_author_copy.py` 按清单验源和回读副本，不会复制 Library、个人配置或其他角色。不会自动添加同级 RolePacks。

## 二　扫描 PMX

下面使用同一 PowerShell 会话。将 `CB_SOURCE_PMX` 设为**制作副本**中实际的 PMX 文件，贴图仍按原相对路径存放在模型目录内。外部文件先由作者整理。

```powershell
$ErrorActionPreference = 'Stop'
$id = 'Nova01'
$project = Join-Path $env:TEMP ("CB-" + $id + "-" + [guid]::NewGuid().ToString('N').Substring(0,8))
$pmx = (Resolve-Path -LiteralPath $env:CB_SOURCE_PMX).Path
python -B -X utf8 ./docs/tools/new_author_copy.py $project
if ($LASTEXITCODE) { throw 'SDK 清单或目标目录不合格' }
$sdk = Join-Path $project 'SDK'
& "$sdk/Kit.ps1" -Step Scan -Role $id -Pmx $pmx
$inspection = Get-Content -Raw -LiteralPath "$sdk/Inspection.json" | ConvertFrom-Json
$inspection.semantics | Select-Object errors, ambiguous, unavailable, eyes, activeEyes
python -B -X utf8 ./docs/tools/inspect_options.py --project $sdk
```

最后一条是辅助盘点，列出候选形态和仍缺的依据。遇历史工程，能找到 Mapping.json 就可以先做这个只读步骤。以实际 PMX、编辑器和独立回读为准。举例见[形态、脊柱与雨水对照](案例.md)。

打开副本的 `Mapping.html` 载入 `Inspection.json` 与 `Mapping.json`。修改后把结果写回**同一副本**，重扫再看差异。`KIT SCAN` 说明读取完成，仍需核对错误、冲突和缺失。首次扫描会为完整表演生成 `PerformancePlan.json`。输入文件改变后请另建工程比较，旧计划绑定源文件摘要。`Audit` 包含能还原原件的资料，禁止装进发布包。

| 核对点 | 如何判断 |
|---|---|
| 52 个驱动关节 | 骨盆到头 6 个，每侧肩臂腕 4 个、下肢 4 个、五指三节 15 个。左右手臂方向和父链必须吻合，不能重复指向同一源骨。仅 `spine_03` 允许在指定上下节存在时取中点 |
| 尺寸 | `scale` 是单位换算，默认值不能代替量尺。转换时只换轴、单位及落地基准。`armReach=0`、`palmScale=1`。静止骨长和指节比例对原件，记录最远目标的不可达量 |
| 附加骨 | 逐根核对权重、父级、继承和刚体。无权重辅助骨可能驱动子骨。空 `secondary` 需确认是否丢掉头发、裙摆、吊坠。`attachRoots` 只接与骨架断开的合法根，保留绑定位置 |
| 分件 | `part` 为 auto、top、head、bottom 或 skip。手臂从上衣中按权重提取，三角形三点都需满足手臂权重条件。缺手臂先查分区和权重，不要用空网格补齐 |
| 材质 | 记录原槽序、纹理、面向、透明与 UV 范围。区分不透明、裁切和半透明，头发卡、睫毛、玻璃各测正背面。共用图集按实际三角形覆盖判定，不能按整张图的透明像素推断 |
| 表演 | 检查 `morphs` 是否有保留顶点上的实位移。左右眨眼同源时检查按中线拆分的结果。`PerformancePlan.json` 和 `表演编辑器.html` 处理眼骨、形变、物理与特效，完整表演要求私有渲染器 |

**自制模型交接**　保留建模软件源工程和可编辑绑定姿势，先检查左右轴、单位、法线方向、UV 接缝、三角形与材质顺序。用一套固定静止姿态和张手、握拳、闭眼对照。可在自己的建模工具中导出 PMX 2.0/2.1，重开核实权重、骨名、形态键和相对贴图，再从扫描进入。导出器由作者选用，本仓库的扫描器只读 PMX。SDEF/QDEF 在这里按线性蒙皮处理，扩展 UV、冲量和软体归档不等于实时还原。非 PMX 直连需自行提供适配器，参照 [prepare.py](../../SDK/Author/prepare.py) 的实际写入顺序和 [StarterHost.cs](../../SDK/Unity/Assets/Editor/StarterHost.cs) 的读取顺序，同时产出展示流、骨架 Profile、四份宿主、材质、模板和绑定姿势。只交 FBX、一个 prefab 或只有身体的 bundle 无法完成注册与第一人称。

### 自制模型从零绑定时，具体要交什么

1. **先冻结可退回的工作副本**。保留原场景、单位、变换、绑定姿势、骨名表、镜像与修改器顺序。单独导出受变形骨架驱动的身体、脸、头发和衣物。控制器本身不能代替网格权重。先处理极小孤岛、零面积面、反法线和未赋权顶点，再在副本上确认三角形顺序和形态索引。没有权重的顶点可能退到骨盆，出现“手套跟着腰走”。
2. **按语义绑定**。原骨可用作者自己的命名。下表是 [binding.json](../../SDK/Author/binding.json) 中要对上的标准键，后缀按角色自己的左右。`Mapping.json` 的 `bones` 值是导出后实际 PMX 中的整数索引，不能填骨名、宿主名称或上一版骨序。辅助旋转、扭转、眼睛、衣物和挂件另保留。额外骨不能挤掉一个手指关节。

| 位置 | 规范键 | 如何验 |
|---|---|---|
| 躯干与头 | `pelvis → spine_01 → spine_03 → spine_05 → neck_01 → head` | 骨盆是身体参考，不要用场景全局移动控制器。中间胸椎缺失时保留键并填 JSON `null`，仅当相邻两节都有效时插值 |
| 左臂和右臂 | `clavicle → upperarm → lowerarm → hand` 分别加 `_l`、`_r` | 依次做耸肩、抬肘、旋前与张手，避免把 IK 目标、扭转辅助骨或武器挂点当作前臂和手腕 |
| 左腿和右腿 | `thigh → calf → foot → ball` 分别加两侧后缀 | ball 对应前脚掌或趾根。脚踝屈伸和踮脚时查鞋底接地 |
| 十根手指 | `thumb / index / middle / ring / pinky` 各取 `_01 / _02 / _03` 再加侧别，例如 `index_02_r` | 近端、中节、末节逐一弯曲。不同导出器的拇指起始序号可能是 0，按实际关节转动选择，别跳到指尖末端辅助骨 |

3. **测试脸与服装**。留一份无表情静止基准。单独导出闭左眼、闭右眼、开口等有真实位移的顶点形变，骨驱动或组合形态另走受支持的表演数据。左右共用同一闭眼形态时转换器按 X 分两侧，脸不居中、跨中线睫毛和鼻梁会影响结果。衣装显隐要有能独立控制的区域。发尾、耳饰、裙摆保留局部权重和父级。透明、裁切和不透明尽量能分辨到各自的槽。
4. **把交换文件重新导入空场景**。通过作者有权使用的导出器生成 [PMX 2.0 或 2.1](../../SDK/Author/pmx.py)。检查顶点、法线、UV、贴图名、材质、骨链和形态逐项能对回原件。贴图和 PMX 的相对目录一并复制。面数或骨序发生变化就重新导出配套数据。不要把原工程里的约束姿态误当 PMX 静止姿态。
5. **再走本页扫描和转换**。本检出 `prepare.py` 按 `(-x, y, -z) × scale` 读 PMX 坐标并另做落地偏移。法线翻 X、Z，UV 纵轴按 `1 - v` 处理。不要在交换文件上重复执行这套变换。换算后左上臂的 X 应小于右上臂。`scale` 必须大于 0.001 且小于 2，骨盆高度修正绝对值小于 0.35。超出先查单位、轴向、离群顶点和脚底基准，不通过改手长解决。
6. **保存一组小对照**。用源文件、重开的 PMX、Unity 回读依次拍同姿势正面和侧面。检查鞋底、肩宽、头身比、掌宽、指节长度和表情恢复。出现差异时先停在第一个发生变化的环节。输出层异常再查宿主、显示流或运行时。对照的数值与图放入个人制作记录。

只想查标准键与宿主的对应，可直接在仓库根运行以下只读命令。内置映射测试还覆盖中日英别名、父链与歧义，见 [TestSemantics.py](../../SDK/Tests/TestSemantics.py)。

```powershell
(Get-Content -Raw -LiteralPath ./SDK/Author/binding.json | ConvertFrom-Json).joints |
    Select-Object source, driver
```

## 三　导出到 Unity 输入

**5.0 的 [Kit.ps1](../../SDK/Kit.ps1) 仍拦截 Build、Repack 和 Verify。** 下方使用本仓库当前的底层制作工具，在新副本中逐段执行。`--build` 是 Blender 脚本的参数。先核对 `Mapping.json` 和 `PerformancePlan.json`，再执行。

```powershell
$convert = '-b --factory-startup --disable-autoexec --python-exit-code 2 --python "{0}/Author/prepare.py" -- "{1}" {2} --build' -f $sdk,$pmx,$id
$proc = Start-Process -FilePath $env:CB_BLENDER -ArgumentList $convert -WindowStyle Hidden -Wait -PassThru -RedirectStandardOutput "$project/export.log" -RedirectStandardError "$project/export.err"
if ($proc.ExitCode -or !(Select-String -LiteralPath "$project/export.log" -Pattern "^KIT PREP PASS $id " -Quiet)) { throw "检查 $project/export.err 和 export.log" }
Select-String -LiteralPath "$project/export.log" -Pattern '^KIT SOURCE LOCK|^KIT PART|^KIT PMX'
```

检查 `Input/<ID>/source.json`、`source.bin`、`renderer.json`，`Profiles/<ID>.json`，SDK 根四份 `*.meshdata`，`Unity/Assets/Sources/<ID>`、`Recipes/<ID>` 与 `ServerTemplates/<ID>/Volcano-<ID>`。手部流末尾的 `CBH1` 保存展示手原始位置和法线，宿主和展示网格的顶点顺序不能各自重排。不要用宿主矫正后的几何覆盖原模型。

### 新建私有 Shader 的实测陷阱

转换会复制顶层 shader 与 cginc。子目录和 hlsl 仍在 Assets 下，私有文件中的相对路径可能失效。首次导入前先执行只读检查。下面只适用于启用私有模板的新角色。

```powershell
python -B -X utf8 ./docs/examples/check_private.py $sdk $id
```

若显示 `Missing relative include`，核对清单后，对未经作者修改的新生成副本执行下一条。若遇 `Review customized`，停下核对私有依赖，不替换作者的代码。

```powershell
python -B -X utf8 ./docs/examples/check_private.py $sdk $id --apply-fresh
if ($LASTEXITCODE) { throw '请检查私有 include 的归属' }
```

工具只核对 `ActorShadows.cginc` 引用的 `CBStyles/TerminatorV1.cginc` 与 `WaterFilm.cginc` 引用的 `RainSurfaceModel.hlsl`、`CBStyles/Gen2/EF43Rain.cginc`。仅在当前模板确有该引用、私有目录缺该依赖、生成物与已核验模板相符时才指回 `Assets/`。已有独立实现优先。新版本模板已修复时可跳过。此步骤不改变 SDK 源码，也不证明所有 Shader 分支已通过。

## 四　构建、调配和独立回读

在已信任的副本中运行。保持同一 Unity 工程未被占用。以下为**基础角色、无专属 DLL、无专属动作**的完整路径。`Starter.Build` 会生成配方、四宿主和展示包，写 ZIP 并启动第一轮验证。日志名每次唯一。失败后旧 ZIP 不视为成品。

```powershell
. "$sdk/Tools/Unity6Checks.ps1"
$run = @{Editor=$env:CB_UNITY; Workspace=$sdk}
$stamp = [guid]::NewGuid().ToString('N').Substring(0,8)
Invoke-CbUnity6 @run -Step "author-$stamp" -Method Starter.Build -Expected @('PF BUNDLES PASS',"KIT VALIDATION PASS $id")
$archive = "$sdk/Build/$id-Server.zip"
& "$sdk/Tools/TestRoleZip.ps1" -Archive $archive -Id $id
Invoke-CbUnity6 @run -Step "verify-$stamp" -Method Starter.Validate -Expected "KIT VALIDATION PASS $id"
```

- 首次生成 `Unity/Assets/Recipes/<ID>/Recipe.asset` 后，可在 Unity 打开**副本**的 `Unity` 工程，选择配方，调整表情、材质、动作或物理，再保存、退出 Unity、重跑本节。更换槽顺序、拓扑或原模要回到扫描与源数据比对。原导出器会保留已存在的部分私有文件，不能假定重导会覆盖旧实现。
- 读 `KIT CONTRACT`、`KIT HOST PASS … rest=True`、`KIT QUALITY PASS … missing=`、`KIT OUTLINE`、`KIT FREE HANDS` 与末尾角色 ID。缺选配通道不一定阻断构建，但若作者要求该通道，就不能判通过。查手长误差、目标间隙与恢复值，保留图和日志。`Starter.Validate` 回读本次暂存资源，ZIP 内容另由 `TestRoleZip` 检查。
- 需要本地插件时看[界限](../architecture/界限.md)，按确切 ID 建立同级受信任 RolePacks、编译并检查扩展。需要角色动作时另走 `BuildBridge.Run` 与包含动作的导出路径，先准备有效动作和配方。不要把上述 `ModelOnly` 结果当带动作包交付。
- `ServerStage` 和 `ServerTemplates` 属于中间输入。发布角色用实际 ZIP 内 `CharacterBridge.Server/Roles/<ID>`。可选卡片另按 [Studio 说明](../../RolePacks/Migration5/Studio/README.md) 和[交付审查](../qa/README.md)组装，基础包没有手工制作卡片也能走原生回退。

## 五　离线注册、资源发现

```powershell
$archives = Join-Path $project ("Archives-" + $stamp)
[void](New-Item -ItemType Directory -Path $archives)
Copy-Item -LiteralPath $archive -Destination "$archives/$id.zip"
$hash = (Get-FileHash -LiteralPath "$archives/$id.zip").Hash
"$hash  $id.zip" | Set-Content -LiteralPath "$archives/SHA256SUMS.txt" -Encoding utf8NoBOM
& "$sdk/Tools/TestRegistration5.ps1" -GameDir $env:CB_GAME -Archives $archives -Roles @($id)
```

只用独立数据和本机依赖，查 `Registration5-…/registration.log`、`discovery.log`。一名基础角色应出现 6 条自定义记录、2 个供应条目、5 个资源，Usec 与 Bear 都通过。重复注册测试故意触发一次拒绝，必须同时看到未产生变更的通过标记。真实注册时遇同类拒绝要查重复 ID。旧 `TestRegistration.ps1` 的参数与语义不同。

## 六　游戏验收与交接

先核对测试范围和备份。[交付与回退流程](../qa/README.md)列出了对应路径。至少检查账号页、总览、头像和自定义近景、角色选择与加载页、持枪检视、首帧和快速换装、藏身处正反机位、首三人称、退出后恢复。需要战局时按约定由玩家操作，保留同帧图和对应日志。记录另一个角色和原版角色的对照，填好制作卡。离线通过与实机通过分开写。

## 已有工程的分流

- `SDK/Tools/New-Unity6RoleCheck.ps1 -Id <ID> -RoleRoot <完整作者目录> -BuildBundles` 用于**已有** `Recipe.asset`、输入流、四份宿主和模板的受信任工程。它调用 `TestUnity6.ps1`，会读取匹配的 `RolePacks/<ID>` 源码，选用已审查的配方脚本。不是任意 PMX 的入口。`-ExtendedHost` 还要比对历史宿主指纹。`-HandRoute` 按对应包的 host、rest 或 recovered 预期选择。该脚本只交付检查工作区和收据。
- `SDK/Tools/New-RolePackages.ps1` 输入是已准备好的 `Roles/<ID>/CharacterBridge.Server.json` 和资源目录。它打包已有内容，不生成原网格、不替你导入动作和卡片。旧包移植要对照其角色专属规则。
- 改动恢复工程时先读 `Assets/Port/Roles.json` 定位实际材质。不要把 `Assets/Port` 当成原始 PMX 工程，也不要用新空白配方覆盖恢复的材质和绑定。
