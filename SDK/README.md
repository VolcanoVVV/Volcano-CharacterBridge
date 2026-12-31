# Volcano-CharacterBridge 开发套件 · 0.9.0 · SPT 5.0.x IL2CPP

使用 **Unity 6000.5.7f1**、PowerShell 7 和 .NET 10 SDK。请从[仓库首页](../README.md)设置 `CB_GAME` 与 `CB_UNITY`。历史工程和对应工具保留在 [4.1-legacy](https://github.com/VolcanoVVV/Volcano-CharacterBridge/tree/4.1-legacy/SDK)。请保留原 Unity 工程输入，升级时另建副本。

## 选择正确的入口

- **做角色**　使用[角色制作指南](../docs/roles/README.md)和[起步页](开始制作.html)。独立 SDK 缺少 `docs` 时请先获取[完整主线](https://github.com/VolcanoVVV/Volcano-CharacterBridge/tree/main)，从仓库根创建干净制作副本。`Kit.ps1` 仅走 `Scan` 和 `Client`，旧的 `Build`、`Repack`、`Verify` 会主动终止。
- **读回已准备的角色**　`Tools/New-Unity6RoleCheck.ps1` 要求现有角色工程。新模型先完成映射、转换、私有依赖核对和 `Starter.Build`。两条路线的输入不可互换。
- **构建框架**　在仓库根运行 `./Build.ps1 -WithDance -WithRoles`，再执行 `./docs/tools/Test-ModuleBoundaries.ps1`。核对[构建与验证](../VERIFY.md)和[依赖审计](../docs/architecture/耦合审计.md)。模型注册测试使用 `Tools/TestRegistration5.ps1` 和带校验清单的独立 ZIP。
- **制作独立动作**　有轨道的工程直接使用[单项导出和迁移](Docs/Dance.md)。只有 UEAnim 时使用[独立制作器](Tools/UEAnim/README.md)。`Tools/TestActionAuthoring.ps1` 提供无私人输入的最小回归。
- **划分职责**　`API` 保存值契约，`Client/IL2CPP` 处理客户端生命周期，`SharedServer` 注册数据，`Dance` 单独打包。`Unity/Assets/Editor` 负责配方与导出，`Unity/Assets/Runtime` 由不同项目选择编译。专属逻辑归同级 `RolePacks/<ID>`。详见[模块界限](../docs/architecture/界限.md)。`Fika` 与 `DanceFika` 仅供历史移植参考。

## 5.0 光照 3.5.1 与 Render API 2

[战局受光与自阴影](Docs/战局受光与自阴影.md) 说明海关檐下日间漫射、开口估计、可选采样记录、曲面方格、顶灯脸影、彩灯保色、夜空实验、旧角色兼容和同机位性能对照。

[新画风接入与验收](Docs/Render33.md) 包含淡彩示例、脸影扫灯、随包装备风格、按槽报告、旧版回退及多视图验证。

## 5.0 次级运动与性能复测

- 以下性能记录来自 0.9.0 的 Motion9 测试构建，使用 Unity 6000.5.7f1 和 .NET 10。兼容已有的角色包与动作资源。达妮娅的风场、裙摆、吊坠改动在 LocalRole.Daniya 插件中，源码位于同级 RolePacks。
- 角色验收的 `Build/Validation/<角色编号>.json` 新增 `motion` 列表，按骨骼层级和蒙皮索引排列，记录分组、父索引、骨长及绑定变换。长度单位为毫米，绑定偏移沿用网格单位。父索引为 −1 时变换相对网格。索引仅供对应模型诊断，不要将其他版本的索引套用到新模型。
- 默认碰撞精度保持「高」。选择「优化 → 角色碰撞精度 → 自动」后，战局全精度角色连续约 0.65 秒低于 44 FPS 时，高档分区接触从三轮改为两轮。连续约 1.5 秒高于 55 FPS 后恢复。预览、手部、远距离规则与固定档位保持原有行为。瞬时卡顿及单帧时长达到 120 ms 会打断累计计时。未启用分区接触的角色不会获得这一收益。
- Ctrl+F8 保留原渲染 ABBA 对照。CSV 末尾增加骨骼准备、骨链、贴合、布片、挂件接触、前臂、接触写回、节点和接触次数。写回耗时已包含在接触阶段中。步数与轮数按角色实例累计，休眠或无接触的帧可能为零。慢帧对应的阶段仅表示同帧观察。用 PowerShell 7 运行 `./Tools/Measure-Motion.ps1 -Csv <报告.csv>`。老报告只汇总已有列。
- Motion9 在 CSV 末尾增加了以下列。原有列顺序保持不变。扫描时用 `Tools/Measure-Motion.ps1 -Csv` 查看贴合超过 20 ms 的帧数和其中各子阶段耗时居首的次数。合计值与子项不一致的样本会被拒绝。

| 字段 | 读法 |
|---|---|
| `motion_before_ms` | 角色预处理，已包含在准备耗时中。 |
| `motion_after_ms`、`motion_upper_ms`、`motion_hem_ms` | 角色后处理、通用上身接触和可选下摆约束，合计为 `motion_fit_ms`。达妮娅的吊坠属于角色后处理。 |
| `motion_fit_cycles`、`thread_cycles` | Windows 当前线程在贴合和整段采样期间执行的周期数。受频率与调度影响。只比较同机同场景的趋势，不能直接换算为等待时间。 |
| `il2cpp_start_bytes`、`il2cpp_end_bytes` | 游戏 IL2CPP 堆在采样两端的已用字节数。其变化包括其他代码的活动，不能用净变化估计本插件分配量或回收暂停时长。 |
| `wrist_samples`、`wrist_late_mm` | 延至主摄像机取姿态时，记录主手从常规更新到取样的位移，扣除根节点平移和旋转。多个角色保留最大值。它反映驱动骨移动，不能当作握持误差。 |

线程和堆探针只在游戏基准运行中读取。计数为零时应先看是否有有效样本。关闭或取消采样后不再读取。手部和布片缓存只在本次求解内有效，保留原始手掌、手指比例与腕部目标。SDK 角色报告的 `arms` 另含每侧从拇指到小指、近端到末端的 15 个腕部局部关节坐标 `contacts` 及其均值（米）、掌面法线、前臂占全臂比例和指腹跨度与掌宽之比。数据用于检查当前模型，不跨角色复用。

- `Tools/TestUnity6Interactions.ps1` 在隔离角色上输出 30、60、120 Hz 标准姿态摘要、预热后的托管分配、强制两轮的节点位置偏差和镜像试验。每种频率包含四秒运动、瞬移和接触档切换。DFTL 与引导发束试验只读取回放，使用原始父节点方向作为目标参考，不写回模型，不作为实机耗时或成品发型验收依据。
- 用 `./Tools/Measure-Motion.ps1 -Reference <旧版Run.log> -Candidate <新版Run.log>` 核对相同角色和输入的回放。要求每种频率下常规求解的位置与旋转摘要一致、预热后求解无托管分配。强制两轮的节点最大位置偏差默认限 1 mm，可用 `-MaxAdaptiveMm` 单独指定实验阈值。此项不检查所有蒙皮顶点或衣物穿插，仍需观看游戏画面。

## 5.0 角色映射与质量检查

1. 在独立角色工作区执行 Scan，用 [Mapping.html](Mapping.html) 同时打开 Mapping.json 和 Inspection.json。扫描保留 PMX 原名和原始索引，识别 52 个主体与手指关节、左右眼和常用 Humanoid、Mixamo 别名。重名候选列在 `semantics.ambiguous`。只有中间脊柱 spine_03 允许留空插值。眼骨单独由 PerformancePlan.json 的 eyes 指定，-1 表示缺失。
2. 新工程会建议五元音、眨眼、嘴角、眉毛及唇宽通道。旧工程可以点「补充旧配置未定义的表情」，保留已填值和显式留空项。检查后保存，再扫描一次。已指定却重名、越界、含非有限值或没有位移的表情会阻止导出，缺少的可选通道可以留空。左右眨眼共用同一来源时按中线拆分。组合形变继续在表演配方中管理。
3. Unity 的 Starter.ValidateRole 和交互测试 Rifles 会从成品包的绑定姿势计算左右手掌心与五指指腹估计点（手腕局部坐标，米），并记录掌宽、上臂长、前臂长和肩至腕的理论距离范围。指腹估计沿末节方向延长 68%，与游戏握持求解一致。整个过程不改变模型比例。
4. 检查结果在 Unity 工程同级的 `Build/Validation/<角色编号>.json`。检查器逐个将 FacePose 通道从 0 设为 100，用 BakeMesh 测量最大顶点位移，结束时恢复权重。已映射通道低于 0.001 毫米、主手误差达到 0.1 毫米、副手达到 1 毫米、释放后骨骼位置误差达到 0.1 毫米或缩放未恢复都会失败。unavailable 表示未识别的可选通道。unreachableMm 是求解前超出手臂可达范围的距离。静态握持检查之外，Rifles 还会以 30、60、120 Hz 检查动态握持和镜头恢复。

从仓库根执行 `python -B SDK/Tests/TestSemantics.py` 可测试映射。完整双角色回归用 PowerShell 7 执行以下命令。工作区需包含 Profiles、ServerStage 和 role-bundles.sha256。

```powershell
./SDK/Tools/TestUnity6Interactions.ps1 -Editor $env:CB_UNITY -Workspaces @($daniya, $perlica) -VerifyInputs -ManagedCloth -WithRoles
```

编辑器回读验证接口和资源。台词播放时的实际口型、地图遮挡及持枪外观仍需在客户端验收。

## 版本和内容界限

保留第三方组件的说明和许可，详见 Unity/Assets/Runtime/EZ/LICENSE.txt、Unity/Assets/lilToon-LICENSE.txt、Unity/Assets/EndfieldRain-LICENSE.txt 及 Unity/Packages 下的依赖说明。源码打包不改变原作者对代码、角色、纹理、声音及其他资源的许可。分发前按各自许可核对。不要直接重新打包已构建过的整个工程。

开发工具与游戏安装包分开。正式发布只取已验证的成品 ZIP，并附带必要的授权和版本说明。默认构建不包含动作包、音乐或游戏存档。

[星穹铁道风格](Docs/星穹铁道风格.md) · [鸣潮 Shader 2.5](Docs/鸣潮Shader2.5.md) · [终末地 Shader 4.3](Docs/终末地Shader4.3.md) · [注册测试与临时文件](Docs/工作区清理.md)
