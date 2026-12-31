# 给一款游戏制作独立画风

[交接首页](../README.md) · [AI 执行书](AI.md) · [模块界限](../architecture/界限.md) · [画风案例](../../SDK/Docs/专属Shader目录.md) · [角色选配](../roles/AI.md)

**从一个材质槽开始。** 固定模型、相机、灯位、后期和帧，留一张带脸、颈、发丝、布料与手的基准图。写下想改变哪个区域、什么条件下变化、其余区域如何保持。只有一人眼部 UV 错位应留在角色数据。同一游戏多角色都需要一套新的材质方程时才增加游戏画风。

## Portrait 合成方式

在最终材质检查 `CBComposite`。新导出器将解析结果写入 `assets/characterbridge.json` 的 `portraitComposite`，回读时再与实际材质核对。不能在配方里单方面要求共享渲染目标。`VisiblePortrait` 必须排在第 0 个 Pass，`CompositePortrait` 在第 1 个。重打包改变校验值不会改变显式选择。

| Shader 标签 | 描述文件 | 合成限制 |
|---|---|---|
| `PremulRGB`、`PremulRGBA` | 同名 | 仅兼容的相邻绘制可按原有策略共享 |
| `EF30` 或 `FilteredRGBA` | `FilteredRGBA` | 保留带滤波的解析方式 |
| `PrivatePremulRGBA` | 同名 | 可以单独裁区，不与其他绘制混合 |
| 缺失或未知 | `Private` | 按私有滤镜处理 |

只有旧资源同时缺少声明与标签才走[历史六个修订的映射](../../SDK/Unity/Assets/Runtime/PortraitContract.cs)。自定义滤镜没有已验证的合成能力时保留默认值。遇到 `CB116` 检查声明拼写，`CB117` 对照实际材质，`CB118` 检查 Pass 顺序。新读者沿用 Render API 2，旧读者仍按原标签处理。

## 画风只替换自己的绘制步骤

公共 [ArtInk](../../SDK/Unity/Assets/ArtInk.cginc) 和 [ActorShadows](../../SDK/Unity/Assets/ActorShadows.cginc) 是可单独编译的默认实现。要改变星穹铁道宽线采样，改[星穹铁道的描线片段](../../SDK/Unity/ShaderSources/Games/StarRail/Passes/ArtInk.cginc) 中的 `TraceRings`。终末地使用自己的[描线](../../SDK/Unity/ShaderSources/Games/Endfield/Passes/ArtInk.cginc)、[接收阴影](../../SDK/Unity/ShaderSources/Games/Endfield/Passes/ActorShadows.cginc)和[绒毛通道](../../SDK/Unity/ShaderSources/Games/Endfield/Passes/FibreShell.shader.txt)。版本选择和材质属性由各自的编辑器适配器负责。

1. 先找公共文件里已有的 `// @cb 名称` 和 `// @end`。这两行间是无扩展时执行的默认内容，可以为空。无需为一款画风修改默认值。
2. 在 `ShaderSources/Games/<Key>/Passes/` 下建立同名文件，只写需要接管的片段。两条标记必须独占一行，中间放完整的局部替换。名称大小写敏感。禁止空覆盖、未知位置、嵌套、重复和标记外代码。
3. 在 [HasPassModule](../../SDK/Unity/Assets/Editor/CBGameShader.cs) 登记该画风需要的文件。缺失应使导出失败。`CBPassModules` 先组合选中的文件，再走原有依赖检查、RestV2 适配和摘要计算。保留 Host1 原文和锁。
4. 新版材质用 `CBInkProvider` 表明是否允许通用补描，用 `CBActorProbes` 表明是否需要角色方向采样。旧标签、旧绒毛属性和旧脸影布局的解释集中在 [RendererCompatibility](../../SDK/Unity/Assets/Runtime/RendererCompatibility.cs)。选择新效果先声明通用能力，避免给相机添加游戏名判断。

## 找到能持久保存的源码

| 要找的对象 | 入口与判断 |
|---|---|
| 现有成品 | [PackageContract](../../SDK/Unity/Assets/Runtime/PackageContract.cs)、实际 renderer、Toon 与 Portrait 材质、Pass、依赖与功能标签。恢复工程另读 `Assets/Port/Roles.json`。不要凭角色所属游戏推断 |
| 角色配方 | `Assets/Recipes/<ID>`、RenderStyle、控制图、手工槽语义、Private。只有单角需要时在这里处理。自动建议仅供初始化 |
| 经典与通用模板 | `SDK/Unity/Assets/Toon.shader`、`Portrait.shader`、顶层 include 和 `CBStyles`。先确认该角色实际走了这条编译路径 |
| 二代宿主与共享算法 | [Host1](../../SDK/Unity/ShaderSources/Host1/) 是有 lock.txt 的冻结快照。[Shared](../../SDK/Unity/ShaderSources/Shared/) 放有约定输入的共享接收器和辅助函数。修改共享输入影响多个画风，需单独评审 |
| 游戏画风 | `SDK/Unity/ShaderSources/Games/<稳定键>/` 下按需要带版本目录。已有部分实现由冻结快照与受控覆盖组合，实际依赖看 [CBShaderIsolation](../../SDK/Unity/Assets/Editor/CBShaderIsolation.cs) 的 Source、Locked、Rewrite 和 Bind |
| 选择与编译 | [CBStyleProfile](../../SDK/Unity/Assets/Editor/CBStyleProfile.cs) 定义预设，[CBGameShader](../../SDK/Unity/Assets/Editor/CBGameShader.cs) 管稳定键及代际，[CBStyleCompiler](../../SDK/Unity/Assets/Editor/CBStyleCompiler.cs) 生成和应用材质，[CBRenderModules](../../SDK/Unity/Assets/Editor/CBRenderModules.cs) 约束光照和雨水组合 |
| 可变的输出 | `Assets/CBGenerated`、临时导出工程、安装 bundle。只改这些位置，下次生成可能丢失。保留对应的源配方、输入摘要和生成步骤 |
| 相机与场景 | `SDK/Client/IL2CPP` 与 `SDK/Unity/Assets/Runtime` 提供真实场景、设备、深度、相机及恢复。游戏画风只消费约定数据，不负责操作相机或注册角色 |

在本次核对的 8 画风基线中，稳定键有 `Genshin`、`Honkai3`、`StarRail`、`Zenless`、`WutheringWaves`、`Endfield`、`Neverness`、`Gouache`。其中淡彩通过 `AdditionalModule` 注册。装备手动项与此目录的差异见[耦合审计](../architecture/耦合审计.md)。`Host1` 中保留的历史分派名不等于可选择画风。先读当前的 Presets、GameKey、隔离测试和 SDK 清单。**终末地 Shader 5.0、SPT 5.0、Unity 6000、SDK 0.9.0、Render API 2 是不同的版本轴。**

## 用一个独立例子学习接入

[PaperDemo.cginc](../examples/PaperDemo.cginc) 是教学用的简单材质。它借用既有漫反射与高光输入，在布料明暗过渡带稍微增暖，避免全屏补亮。它不需要真实模型，不含游戏资产。以下命令在**新建的副本**里追加一个预设，不会把实验键写回原 SDK。

```powershell
$ErrorActionPreference = 'Stop'
$lab = Join-Path $env:TEMP ('PaperLab-' + [guid]::NewGuid().ToString('N').Substring(0,8))
python -B -X utf8 ./docs/examples/make_style_lab.py $lab
if ($LASTEXITCODE) { throw '保留副本，检查预设表或隔离编译器是否已升级' }
$sdk = Join-Path $lab 'SDK'
. "$sdk/Tools/Unity6Checks.ps1"
Invoke-CbUnity6 -Workspace $sdk -Editor $env:CB_UNITY -Method CBIsolationTests.Run -Step paper -Expected 'ISOLATION MATRIX PASS' -TimeoutSeconds 3600
Select-String -LiteralPath "$sdk/paper.log" -Pattern '^ISOLATION|^CB2 MATRIX|^CB2 SHADER PaperDemo|^CB MODULES'
```

[建样例脚本](../examples/make_style_lab.py) 只适配本次 0.9.0 的两种编译器结构。它要求新的目标目录、清单通过、关键位置唯一，遇未知结构直接停止。原有 `SHA256SUMS.txt` 始终保留为**基线**，`PaperDemo.sha256` 单列示例相关文件。示例工程不能冒充正式 SDK。退出实验直接回原检出，不从实验副本整目录同步。

**如何读结果**　7 套预设加示例是 8 套，依赖变异为 8 × 8。8 套加示例是 9 套，依赖变异为 9 × 9。每套分别检查场景开启和关闭，矩阵打印的 scene_pairs 是状态组合数，实际生成 Toon、Portrait、PortraitNoScene 三种。`ISOLATION PASS` 只证明依赖变化的隔离。等完整 `ISOLATION MATRIX PASS` 再记录其余编辑器结果。材质编译不能证明某一成品已选择该画风。

## 从示例变成新游戏画风

### 1　定义输入

- 在同一参考作品中收集有权使用的脸部、头发、布料、金属、透明、背光与暗场样张。先分离材质自身与场景曝光。没有实证的通道写成假设并提供关闭对照。不能根据一张截图宣称还原原游戏 Shader。
- 建逐槽表，至少写原槽名、三角形范围、类别、Albedo、控制图每通道含义、色彩空间、UV、裁切、面向和缺图替代。色彩图和数值遮罩分开处理。不要修改作者的原图导入设置来迁就另一种语义。
- 用统一的调试灯，从无光、主光到局部灯分步加回。先完成一个不透明普通槽，再处理脸与颈、眼、头发、五金、薄纱和特效，最后做光照、雨水与描线组合。

### 2　登记稳定键

1. 在仓库分支的作者工具增加单独的 Look，并在 `CBGameShader.GameKey` 为它定义稳定键。保留旧键和序列化值，先验证默认 Legacy、显式 Second 和从旧草稿回退。不同语言的显示名和控件顺序不能成为运行时识别条件。
2. 建 `ShaderSources/Games/<Key>/CBStyles/Gen2/<Key>.cginc`。已有版本化路线照对应解析器组织。识别为 `AdditionalModule` 的新键由编辑器显式选择并检查文件与重名。在早期 7 画风检出，该入口尚不存在，示例在编辑器侧保留旧拒绝逻辑，仅放行确切的新键与文件。**不修改 Host1/lock.txt 或冻结分派表。**
3. 构建绑定只包含本画风及获准的宿主与共享依赖。即使有编译期条件，Unity 导入器也可能追踪未激活的 include。使用明确的引号路径，避免宏拼路径、父目录跳转和跨游戏引用。检查生成的分派只有目标键。若两个游戏共用真正独立的算法，先说明输入输出、回退及第二个场景，再评审是否抽到 Shared。
4. 同步 `CBIsolationTests` 的期望集合和 `CBGameShaderTests` 的矩阵计数。若启用描线、专属面部或气候新特性，补对应断言，不能删掉旧画风约束。新增 SDK 输入在正式维护阶段完成独立测试后纳入校验清单，复核干净检出。

### 3　写材质方程

以示例中的通用二代入口 `float3 CB2Game(CBStudioData s, CB2Pixel p, out float tone)` 为例。从 `CB2Diffuse` 取得亮暗和色带位置。`tone` 必须赋值。用明确的材料语义将效果限制在目标区域，适度加入 `CB2Sheen`，经 `CB2Finish` 回到宿主。`CB2_FACE_CONTACT` 用于脸部接触条件。不同既有版本可能另传静止或世界坐标，应核对当前生成签名。不要为了一个材质更亮而写全局曝光、常亮下限或覆盖夜视输入。

- **脸影**。固定表情扫灯，再固定灯扫表情。核对头部前向、侧轴、光向、线性遮罩、单通道镜像或双侧 RG，反相顺序和极点。先使用左右显著不同的测试图。带 CBFaceSweep 的副本可用脸影扫灯。无该工具时做同机位人工对照。眼内保护、鼻翼、颈部衔接和刘海阴影分别观察。
- **透明与遮挡**。先确认不透明、Alpha 裁切、普通透明或预乘分支，检查写深度、混合、边缘和排序。保留既有 Pass 名称、LightMode 和顺序。专属额外 Pass 需要匹配的绘制端和停用回退。Maple 与 Xingjie 的预乘规则不能推广到所有画风。
- **顶点通道**。查包内 `vertexLayout`、现有 UV、颜色、静止流、描线和水滴占用。RestV2 与旧布局分测。若要新通道，先写清读写双方和旧包退路，不要在角色工具中覆盖别人的数据。
- **水与设备**。遵守[雨水选型表](../roles/AI.md)。确认天气已输入、材质支持、区域烘焙存在，再看算法。对比干态、雨停、顶棚与涉水。热成像、夜视、无灯、缺少环境输入分别验证。
- **装备**。需要同风格装备时，先检查当前契约是否支持 `GearStyle1` 四个受限数值。缺少时不注入任意 shader 名或路径。角色特有挂点仍归角色扩展。

### 4　证明只改变目标

先对原作品做基准导出。只改一个新文件，检查选中画风的生成依赖与预期变化。未选择该画风的独立角色应保持相同生成来源和可复现画面。比对实际 shader、关键字、Pass、运行时标签、材质槽、纹理与 fallback。ZIP 文件摘要会受时间和打包顺序影响，不宜单凭 ZIP 差异判断着色变化。

在同机位让两人同时存在，再交替加载、关掉扩展、恢复旧配方。保留原图、变更图、编译日志、依赖清单与未验证项。游戏内验证另见[验收矩阵](../qa/README.md)。历史资料中 `NewShaderModule.ps1` 对应 Foundation 本地模板方案，不能代替 Gen2 的画风登记和依赖隔离。
