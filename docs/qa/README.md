# 验收、交付与回退

[交接首页](../README.md) · [AI 验收单](AI.md) · [现有测试细节](../../VERIFY.md) · [整批重建记录](../../RolePacks/Migration5/README.md)

## 先确定这轮要证明什么

举例，换了一张眼影遮罩，先交同角色、同镜头的开关对照和打包回读。改了所有游戏共用的受光输入，则需要跨画风、世界相机、不同设备和老包回退。把受影响的路径写成检查项，缺少条件就标明，避免用别处的绿灯填空。

| 证据层 | 可以回答 | 仍待回答 |
|---|---|---|
| 受信任检出、收据和 SHA-256 | 本地拿到的字节是否一致 | 来源能否信任，授权范围，安装的是哪一批 |
| 编译、静态语义、配置键比对 | 工具能否识别输入，有没有漏登记或断引用 | 注册是否真的发生，改动有没有画面效果 |
| Unity 6 构建与另一进程回读 | 资源可否独立加载，材质、手部与表情检查结果 | EFT 实际相机、深度、动画顺序、玩家档案 |
| 多角色同驻 | 宿主、展示包、动作和卡片是否能共存 | 快速切换、释放、不同地图和多人性能 |
| 隔离注册与客户端发现 | 当前包在测试夹具能否注册，数据能否被发现 | 服务端实际配置、已安装插件、换装持久性 |
| 本次游戏日志与画面对照 | 具体角色、镜头、设备和配置下的结果 | 未覆盖的版本、组合与回退 |
| 卸载、恢复或跨版升级演练 | 旧配置和原生角色能否恢复，旧包能否继续用 | 其他版本和外部模组需要各自的证据 |

每轮收据至少留 Git 提交和工作树差异、SDK 清单摘要、Unity / EFT / SPT / API 版本、输入 ID 与包摘要、命令、退出码、日志位置、镜头与预期。不要把档案、用户名、机器路径、会话令牌或受限截图提交到公开仓库。

## 选取最小的离线检查

以下命令在 **5.0 Git 根目录**的 PowerShell 7 中分段执行。`CB_GAME` 指向具有匹配 interop 的 SPT 5.0.x RELEASE 根目录，`CB_UNITY` 指向 Unity 6000.5.7f1 的 Unity.exe。完整客户端需 Windows x64、D3D11、.NET 10 SDK。素材与脚本先在隔离副本核实来源。每条命令检查退出状态，失败时停止后续交付。

### 文档与登记数据

```powershell
git status --short --branch
git rev-parse HEAD
Get-Content SDK/VERSION
Get-FileHash SDK/SHA256SUMS.txt
python -B -X utf8 docs/tools/check_docs.py
python -B -X utf8 docs/tools/build_book.py --check
```

第一项 Python 工具只用标准库，检查本套链接、目录归类、技能和模型登记。第二项需要 `markdown-it-py==4.0.0`，只对比离线书。手册变动后去掉 `--check` 重建。查看网页无需 Python。已有历史证据时另执行下列比对，`CB_PROOF` 指向下层直接出现各角色 ID 的 `Proof` 目录。

```powershell
python -B -X utf8 docs/tools/check_docs.py --proof "$env:CB_PROOF"
```

这会把[模型案例表](../roles/案例.md)与历史报告逐一比对。缺少外部证据时只报告未做该项。新批次出现不同结果需保留旧收据、辨明输入变化并单列新结果，不能改新报告迎合旧表。

### 手册与工具本身也要回归

维护了工具或技能时，从 Git 根追加下面的检查。Python 测试用标准库和自己新建的试件，技能安装检查需要 PowerShell 7。网页的交互检查可选，需要已经可用的 Node、Playwright 和 Chromium。若没有 Playwright 管理的 Chromium，`CB_BROWSER` 可指向本机 Chromium 系浏览器的可执行文件。脚本以独立无界面、离线模式打开本地网页，不连接已有浏览器。

```powershell
python -B -X utf8 docs/tools/test_guides.py
pwsh -NoProfile -File ./docs/tools/Install-Skills.ps1
node docs/tools/test_reader.cjs
```

[工具测试](../tools/test_guides.py)覆盖路径、清单、定制文件保护、案例判读、差异审查和技能的重复安装与冲突保护。[页面测试](../tools/test_reader.cjs)覆盖两种宽度的目录、搜索、跳转、表格滚动、打印与禁脚本阅读。新增章节时检查 [chapters.py](../tools/chapters.py)、两种读者的章节数与手册入口。

### 选择构建入口

| 这次改了什么 | 对应入口与条件 |
|---|---|
| 映射或扫描规则 | `python -B -X utf8 SDK/Tests/TestSemantics.py`，再用真实输入检查歧义与丢权重。没有可分享模型可先跑[合成路线](../roles/README.md) |
| 共享 Unity 输入或脚本 | `./SDK/Tools/TestUnity6.ps1 -Editor $env:CB_UNITY -VerifyInputs`。需要资源时加 `-BuildBundles`。仅脚本检查不含完整资源构建 |
| 单个新 PMX | [扫描、导出、Starter.Build 与独立回读](../roles/README.md)。如需验证从零可复现，用空目录走 `Invoke-Probe.ps1 -Destination <新绝对路径> -Registration` |
| 已登记扩展的旧工程 | 先查 [New-Unity6RoleCheck](../../SDK/Tools/New-Unity6RoleCheck.ps1) 的输入与配方，匹配 `RolePacks/<ID>` 源码。`-BuildBundles` 会执行工程脚本，仅运行已审查项目 |
| 新游戏画风或生成器 | [隔离实验](../shaders/README.md)，对照无关画风的依赖、编译、材质绑定与开关，打包和回读需要另测 |
| 原生回调、资源生命周期、工坊或服务端 | 完整构建和离线交互，再按下方选择实机镜头。`TestClientStartup.ps1` 检查当次客户端初始化，实机画面需要另验 |
| 独立动作 | `./SDK/Tools/TestActionAuthoring.ps1 -VerifyServer` 生成中性轨道，检查单项、批量、配套表情、回读、ZIP、SPT 回调与客户端清单。可加 `-Count 254`。从 Blender 开始的测试见[制作器自检](../../SDK/Tools/UEAnim/README.md)。可另用 `./SDK/Tools/TestActionModules.ps1 -Bundles $files` 检查实际资源 |
| 插件与接口 | 核对实际引用、已装程序集版本，分别测试扩展存在、缺席与卸载。`ABI scanned 0` 时没有测到角色 DLL |

```powershell
# 常规客户端与共享服务端，二选一
./Build.ps1 -GameDir $env:CB_GAME -Editor $env:CB_UNITY
# 带已登记角色扩展检查与可选动作组件
./Build.ps1 -GameDir $env:CB_GAME -Editor $env:CB_UNITY -WithRoles -WithDance
```

[BuildClient](../../SDK/Tools/BuildClient.ps1) 在 `SDK/Build/Packages` 下按次建目录，主包、Dance 包、角色数据与 LocalRole 插件按实际清单核对。`-WithRoles` 负责构建并验扩展，不能代替分发角色 ZIP。`-CoreOnly` 跳过共享服务端，`-SkipUnity` 依赖匹配的已验证资源。当前 `-FikaDll` 会被拒绝。命令没有授权把文件装进现用游戏。

```powershell
# CB_WORK_A、CB_WORK_B 是已经回读过的独立角色工作目录
$workspaces = @($env:CB_WORK_A, $env:CB_WORK_B)
./SDK/Tools/TestUnity6Interactions.ps1 -Editor $env:CB_UNITY -Workspaces $workspaces -VerifyInputs
# 已安装且确认有扩展目录时，只读取接口元数据
./SDK/Tools/TestExtensionAbi.ps1 -GameDir $env:CB_GAME -Assembly "$env:CB_GAME/BepInEx/plugins/CharacterBridge/CharacterBridge.dll" -VerifyInstalledApi
# 这对配置需来自受保护的本机副本
./SDK/Tools/TestWorkshopIndex.ps1 -LegacyConfig $env:CB_CFG_41 -CurrentConfig $env:CB_CFG_50
```

交互输入逐份包含 `Profiles`、`ServerStage` 和 `role-bundles.sha256`。交互脚本的 `-WithRoles` 试点只接受 Perlica、Daniya，不能直接塞进全部扩展。附加选项见[交互脚本](../../SDK/Tools/TestUnity6Interactions.ps1)。动作实测还需配套的通用动作包和摘要。工坊脚本要求特定 4.1 样本的 **424** 个唯一键，统计同名项。还要追踪选项的消费者、刷新、重置与关掉后的恢复，不能用同名数量代替行为测试。

### 单包和多包验收

1. 先用 [TestRoleZip](../../SDK/Tools/TestRoleZip.ps1) 检查单角归档。`-DataOnly` 适合隔离数据检查。登记过扩展的完整交付还要用无该参数的验收并备好对应 Release 构建。核对预期 DLL 和许可，避免把可执行文件混入服务端角色目录。
   对带本地扩展的角色另跑 `./SDK/Tests/Test-RoleExtensions.ps1 -Archive "$env:CB_ROLE_ZIPS/$id.zip" -Id $id`。先核对完整原包，再测缺文件、错路径、篡改和可选卡片过期。旧包与新编译的 DLL 摘要不同应先确认构建标记和实现变化，不能用数据注册成功替代完整验收。参阅[达妮娅实例](../architecture/耦合审计.md)。
2. 准备只包含本轮 ID 对应 `<ID>.zip` 和 `SHA256SUMS.txt` 的归档目录。每行是大写 SHA-256、两个空格与文件名，路径与大小写保持一致。先与来源可信的交付摘要比对，不能事后重算一份就当来源有效。
3. 运行[隔离注册](../../SDK/Tools/TestRegistration5.ps1)，它编译测试并在 SDK 的 Build 下建立夹具。记录 `registration.log`、`discovery.log`。检查注册数、外观、商人条目、阵营及重复行为。不要把夹具当真实存档。
4. 多角色发布再验证所有宿主内部文件名和 CAB 互不冲突。匹配 `cards.txt` 的模型 CRC 和三张图摘要。旧包没有卡片时测回退。历史 20 角色批次为 **80** 个宿主、**60** 张卡片、含专属动作在内共 **101** 个 bundle。这是[该批规格](../../RolePacks/Migration5/README.md)，新批依实际依赖计算。

```powershell
# CB_ROLE_ZIPS 指向上述目录。按本轮实际包名调整 ID
$ids = @('Perlica','Daniya')
foreach ($id in $ids) {
    ./SDK/Tools/TestRoleZip.ps1 -Archive "$env:CB_ROLE_ZIPS/$id.zip" -Id $id
}
$fixture = $null
./SDK/Tools/TestRegistration5.ps1 -GameDir $env:CB_GAME -Archives $env:CB_ROLE_ZIPS -Roles $ids -Result ([ref]$fixture)
```

## 在游戏里复现一次，而非每改一行就重启

先用离线矩阵剔除已知失败，列出尚无证据的动作。由用户手动进战局的约定下，只分析用户提供的结果与日志。选择同一进程、同一机位的前后片段，记清哪一段在切换后。新启动会覆盖 `BepInEx/LogOutput.log`，保留与本轮时间对应的相关片段，分享前脱敏。

| 场景 | 最小观察 | 必须同时看的反例 |
|---|---|---|
| 账号选择 → 总览 → 自定义 → 成就、PMC 和加载 | 首帧、稳定帧、近景卡片、检视、握持、原骨与展示骨 | 同镜头原版人物、无扩展人物，快速离开再进入 |
| 左 Ctrl + F11 | 改一项、关闭、换角色、返回、重开后检查保存与还原 | 关闭功能后无残留，专属参数不串到其他人，写档前有备份 |
| 藏身处 V 与舞蹈 | 记录角色朝向、镜头角度、背景物件和角色亮度，环绕一周，退出 | 同点第一人称、停舞、无插件基线和反方向，分别记录消失与变暗 |
| 战局第一和第三人称 | 持枪、瞄准、换弹、近战、切物品、手腕与指节、倍率 | 可选组件缺席、恢复第一人称、输入和原模型恢复 |
| 受光和表演 | 屋檐明暗、雨水、夜视与热成像、注视、眨眼和语音 | 固定机位，同动作不同设备、不同材质和无表情模型 |
| 正常离场 → 再进 | 看相机、覆盖状态和资源是否释放，下一局能否重新绑定 | Alt+F4 仅能说明进程中断，无法验正常释放 |

性能要记录构建类型、分辨率、天气、同屏人数、冷启动与预热、帧时间分布、分配和释放。拆开渲染提交、骨架、物理和资源等待。相同条件比较，注明使用的样本和观测工具。参见[现有性能记录](../../PERFORMANCE-5.0.md)。

## 单动作与混合安装的验收

先执行[独立导出与迁移回读](../../SDK/Docs/Dance.md)。新导出用 `TestActionAuthoring.ps1 -Count 254 -VerifyServer`。手头有旧库时用 `TestActionMigration.ps1` 将一份旧库与本批完整的独立文件放在同一 Unity 进程，按轨道逐字节比较动作与表情，核对音频元数据、位移和道具。测试会在动作开始、中间和结束时采样，检查道具挂载、隐藏与释放。旧库转换还会比对原有编码流。仅有清单和名称一致不能证明内容一致。

再用 `TestActionModules.ps1 -Bundles $files -Profiles $profiles -TravelDirectory $travel` 检查同驻。`$files` 是选定的单项 bundle 路径数组，`$profiles` 是各角色骨架 JSON 路径数组，`$travel` 是可选的 CBX 目录。检查 `CB CATALOG` 中的可用数、私有数、逐项移除和恢复结果。此项使用骨架配置，没有真实面部网格。只包含形态键的动作和实际播放效果还需配套模型。

完整角色检查把 `-Profiles` 换成 `-RoleFolders $folders`，使用已验证副本的各个 `Roles/<ID>` 目录。按需加 `-SharedRenderer $renderer`，加载本次编译的 `characterbridge-render.bundle`。Unity 同时持有展示模型、面部网格、配套动作和独立动作。核对 `rendererChecks`、`companionItems` 和每个角色的撤回记录。这一步未启动游戏或绘制游戏画面。

本机五份旧库里有三项试点内容与大库重复。去重后有 95 项源工程导出和 4 项保留原编码的单项。共 99 个独立文件，94 条额外位移被识别。本批结果如下，源码检出不附带受限素材。

| 组合 | 已观察结果 |
|---|---|
| 仅三份骨架配置与 99 个独立文件 | 达妮娅、佩丽卡各 98 项，星姐另有 1 项专属待机。共 295 次移除和恢复 |
| 本批 Core 渲染包、20 份展示模型、角色自带动作与 99 个独立文件 | 20 份渲染契约通过。佩丽卡的角色包自带待机，星姐的待机来自独立文件，两人各 99 项，其余 18 人各 98 项。共 1961 次独立动作移除和恢复 |
| 同一个服务端 DLL 配合上述角色与独立动作 | 5.0.0 与 5.0.1 隔离服分别登记 20 个角色和 99 项独立动作并正常退出。资源与注册检查覆盖 101 个角色资源包、60 张缩略图和 40 个报价，113 套原服装不变 |

独立执行 `TestRegistration5.ps1` 和 `TestActionModules.ps1` 时，测试项目与其引用会编译到当次 `harness/`。避免不含 Unity 资源的验证 DLL 覆盖交付构建。`Build.ps1` 的 `-UseBuiltClient` 是内部调用，检查的是刚构建的 Core 与 Dance。交付前核对成品内的 DLL 摘要，不能仅凭版本号或某次 `bin/` 里的文件判断。

`$archives` 应指向有校验表的角色 ZIP 目录，`$modules` 指向所选动作目录。以下命令在独立副本启动监听本机的测试服，由探针在启动验证后正常停止，不应指向活动安装的用户数据目录。

```powershell
$files = @(Get-ChildItem -LiteralPath $modules -File -Filter '*.bundle' | ForEach-Object FullName)
./SDK/TestRegistration.ps1 -Archives $archives -Role Perlica,Daniya -ActionBundles $files -KeepTest
```

核对每个角色的 6 个外观、2 份报价和每个 `[CB.TestOnly] action … verified`，最后应有 `SPT HOST PASS` 与正常退出。仅此结果不能证明轮盘出现或客户端画面正常。单机手测时，用原组合先保存旧轮盘，再做 0 → 1 → 2 → 1 → 2 的安装、移除、恢复。每步重启两端，分别核对共享动作、私有待机、收藏、空位、编号冲突和已分配的槽。最后撤下 Dance，确认核心可用且按键、相机和道具都已恢复。

## 检查合包的实际插件目录

`./Build.ps1 -WithRoles -WithDance -Unified` 会对 `Install/` 里的成品执行 [BepInEx 发现测试](../../SDK/Tests/IL2CPP/InstallDiscovery.cs)，只把 DLL 展开到独立临时目录。`DISCOVERY PASS` 要求入口标识、路径、进程过滤和依赖正确。完整组合预期 11 个插件入口，含兼容标记。核心单独构建应为 2 个。保留 `PACKAGE PASS`、`DISCOVERY PASS` 和同一轮 `SHA256.txt`。实机另核对启动、旧插件重复、角色目录及动作资源解析，不能把发现结果当作已执行或可游玩。

## 跨补丁验证

安装目录名不能证明运行版本。确认 `SPTushonka.Custom`、`Common`、`Reflection` 与服务端 `Server.Core`、`DI`、`Common` 同属一个正式补丁。客户端产品版本示例为 `5.0.1+…`，服务端为 `5.0.1-RELEASE+…`。加载器和服务端按 `~5.0.0` 接受 5.0.x 正式版，继续检查 EFT 1.3.5.48982、Unity 6000.5.7f1 和 BepInEx 6。预览版、跨次版本和错配的安装会被拦截。各补丁首次启动后核对 interop 与本轮日志。

先在独立检出中用最低支持版本生成 `Install` 下的 ZIP。`$floor` 和 `$target` 是两个完整、可信的安装根，`$zip` 是同一个已核对的合包路径，`$archives` 是角色 ZIP 目录。只测核心时改用 `-CoreOnly`，按构建实际选择 `-WithRoles` 和 `-WithDance`。下列检查不启动游戏。

```powershell
./Build.ps1 -GameDir $floor -WithRoles -WithDance -Unified
./SDK/Tests/Test-SptCompatibility.ps1 -GameDir $floor  -Archive $zip -WithRoles -WithDance
./SDK/Tests/Test-SptCompatibility.ps1 -GameDir $target -Archive $zip -WithRoles -WithDance
./SDK/Tools/TestActionModules.ps1 -ReferenceGameDir $floor -GameDir $target
./SDK/Tools/TestRegistration5.ps1 -ReferenceGameDir $floor -GameDir $target -Archives $archives -Roles Perlica,Daniya
```

[兼容性检查](../../SDK/Tests/Test-SptCompatibility.ps1)隔离编译测试程序，用目标加载器读取 ZIP 中实际插件及 `SPTushonka.Custom` 的元数据，核对依赖范围、直接引用的最低程序集版本和合成日志夹具。两次 `SPT PATCH PASS` 的 SHA-256 必须一致。需要实际隔离服时再跑上文的 `TestRegistration.ps1`，指定 `-ReferenceGameDir $floor -GameDir $target`。该步骤从同一份源码按基线重新构建服务端，使用目标版本的 SPT 启动。发布核查时还需比对测试服和 ZIP 中的服务端 DLL 摘要。

本次对照中，旧版依赖 `5.0.0` 在 5.0.1 被拒绝。反过来，直接用 5.0.1 编译的 DLL 引用了 Il2CppInterop.Runtime 1.6.30，5.0.0 只有 1.6.26。以 5.0.0 为基线的合包通过两个版本的发现与依赖检查，另测了两个版本的隔离服务端。还没有以本批 DLL 做 5.0.1 游戏画面验收。未来新补丁即使通过版本规则，也需重跑这些检查及实机回归。

实机启动前记下 `$started = Get-Date`。在已备份且安装好对应合包的测试实例启动后，运行 `./SDK/Tools/TestClientStartup.ps1 -GameDir $target -Archive $zip -StartedAfter $started`。脚本核对已装 Core、API 摘要和最新会话的 SPT Custom 版本、初始化顺序、LateUpdate。只有已采集 600 帧时才加 `-RequireSample`。如实机启动失败，先找最早一条依赖或类型错误，区分精确版本、缺失 API、旧目录重复、interop 生成失败和角色资源加载失败。

## 0.9.0 发布判断

| 对象 | 当前可以做什么 | 进入下一阶段前的证据 |
|---|---|---|
| SDK 作者工具 | 小范围 Alpha 试制，分开验证模型、画风与单支动作 | 由另一名作者在干净检出从有权使用的原件开始，完成建模输入、配方、材质、动作、独立回读、更新及回退。验证无私有路径、完整授权和失败提示 |
| 单机客户端与共享服务端 | 内部 Alpha 候选。可审核源码和隔离安装包 | 同一批 DLL 在干净 5.0 实机完成全新安装、旧目录升级、无扩展启动、两名角色换装、重登、正常离场与撤回。覆盖冷加载、检视和双骨架，检查藏身处反向剔除、第三人称与舞蹈的受光差别 |
| 公开 Beta | 先收集上述实机证据，声明测试范围和已知问题 | 交叉复核天气、夜视、热成像、语音、工坊写入、同屏性能、动作增删和异常恢复。对可能损坏档案、卡住角色、覆盖其他模组或出现持续严重画面问题的情况先修复并回归 |
| 正式版 1.0.0 | 待 Beta 稳定后决定 | 固定接口和升级约定，明确仍依赖核心的七个扩展的兼容策略。复查所有交付角色、跨画风、旧档和长时间切图。公布可复现构建、校验、许可、迁移、回退及支持范围，核销阻断问题 |

第三方模组和 Fika 本轮不列入单机支持。仓库源码公开、提供内部试用包、创建公开二进制发行版是独立操作。

## 发包与回退

- **按用途交付**。使用者需要匹配的核心、API、服务端与所选角色，Dance 和动作资源另核。作者拿到的是带输入、工具与说明的工程。恢复工程、源码仓库和成品 ZIP 的输入能力不同。不要承诺公开仓库能独立重建受限原模。
- **署名与授权**。按 [LICENSE](../../LICENSE)、[第三方声明](../../THIRD_PARTY.md)、[SDK 随附声明](../../SDK/CharacterBridge-Licenses/THIRD_PARTY_NOTICES.md)、[角色扩展说明](../../RolePacks/LICENSE.md) 核对每件输入。对模型、表情、贴图、配音、动作、音频和派生资料分别留来源与许可。无法确认分发范围的项目保留在本机，单列缺口。
- **备份与恢复**。先记录已装路径、摘要和组件关系。操作安装前退出相应进程，保留配套 DLL、配置、动作、角色和档案副本。真实换装会写档。撤下角色前先用支持的界面换回存在的原版外观并确认重登，或恢复匹配的已备份档案和原组件集合。不要删除用户进度，用一版的角色搭配另一版的宿主，或在运行中覆盖文件。
- **标注发布程度**。仅单机离线通过可做内部验证。有限试用列明确切环境、已知缺口和回退。扩大试用前应有独立安装与实际换装、离场、卸载、重装结果。正式发布再核公开交付范围、旧档与多角色、场景回归、性能、重大问题、可复现构建与支持范围。版本名本身无法证明成熟度。发布与推送另按用户指示。
