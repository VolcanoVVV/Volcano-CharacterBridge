# 4.1 角色与 Shader 迁移到 SPT 5.0

本目录记录 20 个角色从本机已验收资源到 5.0 包的构建过程。使用 CharacterBridge SDK 0.9.0 的 3.5.1 光照实现、Render API 2 和 Unity 6000.5.7f1。角色网格、贴图、作者说明与运行包留在本地。仓库只记录迁移代码、测试和配方差异。

- 若要安装，请看[角色包说明](Install.md)。发布目录的 `index.html` 提供中文和 ID 搜索，可对照头像、上装、下装、肖像、场景和描边。
- 若要编辑或重新构建角色，请解压 `CB-Models-Shaders-Unity6.zip`，用 Unity 打开其中的 `SDK/Unity`。见[工程说明](Studio/README.md)。这条路径可以独立使用，无需 4.1 安装或下文的历史工程。
- 若要从已验收的旧交付物重新迁移，请按下文准备本地输入。构建只读旧工程和旧安装，另建 Unity 6 工程。发现角色清单、资源指纹或绑定约定变化时先检查差异，保留原件和失败现场。

## 资源与版本决定

[roles.json](roles.json) 以 4.1 末版登记的 21 个 ID 为准，排除 Urara，包含 Demo59。相同 ID 的研究副本不会注册第二次。每个角色各含展示模型和上衣、下装、头部、第一人称手臂四个宿主。另有佩丽卡专属动作，共 101 个资源包。

1. `Prepare.py` 先对照 `Candidate.json` 的角色集合和 4.1 展示包摘要。18 个角色用旧成品的几何、绑定姿势、纹理和角色参数恢复。达妮娅与佩丽卡以已验收的 5.0 成品为输入，另核对最初的 5.0 收据。全程不加载 4.1 的程序集或编辑器脚本。
2. `HandRest.py` 使用原始手臂分区、纹理坐标、三角形顺序及共享索引建立顶点对应，恢复 16 个旧角色缺少的手部原始姿势。映射冲突或歧义会中止。第一和第三人称均保留角色的原始比例。芽衣补齐左右眨眼，枫糖修正落地位置，枫糖与星姐保留预乘颜色合成。萤和伊冯保留半透明材质，伊冯另接入专属物理控制。
3. `Editor` 通过当前 SDK 编译普通画风、绝区零和角色专属 Shader。逐角色检查场景 Toon、肖像 Portrait 和四个宿主的实际材质绑定。佩丽卡重建时部分骨骼包围盒会变，两个先行角色的展示包均在新编译 Shader 数据一致后保留已验收版本。宿主由 Unity 6 重建。
4. `Publish.py` 对照本地 Git 对象 `fd2d39a0b66a05e521c6339158fd0f140eb9e8c9` 的 139 个 Shader 和 include 文件与 5 份模板及锁定清单。所有路径均保留，8 处版本差异采用当前 SDK 实现。逐个比对独立重建与实际发布包的着色器编译数据。详情见发布目录的 `Proof/shaders.json`。
5. `RoleHostCatalog` 给每个角色的四个宿主分配独立的内部构建名，保留游戏加载路径。旧的 80 个宿主只有 4 个内部文件标识，换角色时 Unity 会拒绝同时加载同名文件。`Verify.py` 核对 CAB 唯一性，`Test-Catalog.ps1` 在导出工程里先加载达妮娅，再保持全部展示包、动作包和 60 张缩略图驻留，逐个检查全部宿主的预制体、名称和 LoddedSkin。发布时对照该进程读过的资源摘要。
6. `RoleCardBaker` 从完整展示模型按骨骼和网格边界取景，分别生成三张透明方图。每个角色的 `cards.txt` 记录模型 CRC 与三张 PNG 的 SHA-256。独立工程重新生成与本次模型配套的图片及校验记录。源模型、贴图与绑定姿势保持不变。

## 在工作区复现

从 SPT-Character 工作区根目录使用 PowerShell 7。需要 Windows x64、D3D11、Unity 6000.5.7f1、.NET 10 SDK、Git 和带 UnityPy 的 Python。本次使用 Python 3.13.11 和 UnityPy 1.25.4。5.0 环境应已有对应的 IL2CPP interop、客户端、服务端和通用动作包。SDK 输入以本地 `SDK/SHA256SUMS.txt` 为准。以下各段在同一个会话执行。

先设置 `CB_GAME` 为 5.0 根目录，`CB_UNITY` 为编辑器可执行文件，`CB_LEGACY_ROLES` 为 4.1 的 `SPT_Runtime/user/mods/CharacterBridge.Server/Roles`，`CB_PILOT_ROLES` 为最初 5.0 的同名目录或其受保护备份。两个先行工程需要保留原来的 `role-bundles.sha256`、配方和 Unity 输入。首次导入会检查收据。避免用后续实验包充当先行基准。

下例 `$shared` 沿用该批历史安装路径。已迁移到统一目录时，改指向对应的原始 `cb-actions-pilot-common.bundle` 备份或共享服务端内的同名整库。复验时直接读取该文件，无需在活动服务端重新安装旧模组。当前单支导出与旧库升级见[动作手册](../../SDK/Docs/Dance.md)。

```powershell
$ErrorActionPreference = 'Stop'
$repo = (Resolve-Path './Volcano-CharacterBridge').Path
$sdk = Join-Path $repo 'SDK'
$m = Join-Path $repo 'RolePacks/Migration5'
$game = (Resolve-Path -LiteralPath $env:CB_GAME).Path
$editor = (Resolve-Path -LiteralPath $env:CB_UNITY).Path
$shared = Join-Path $game 'SPT_Runtime/user/mods/CB-Actions-pilot-common/bundles/characterbridge/actions/cb-actions-pilot-common.bundle'
$import = @{
    Audit = (Resolve-Path './Maintenance/AllActors31').Path
    Characters = (Resolve-Path './Characters').Path
    PilotProjects = (Resolve-Path "$sdk/Build/Light34/RolesC").Path
    LegacyRoles = (Resolve-Path -LiteralPath $env:CB_LEGACY_ROLES).Path
    PilotRoles = (Resolve-Path -LiteralPath $env:CB_PILOT_ROLES).Path
    Editor = $editor
}
$work = & "$m/Import-Roles.ps1" @import
$test = @{ Workspace = $work; Editor = $editor; SharedActions = $shared }
$models = & "$m/Test-Motions.ps1" @test -Group Models
$pilots = & "$m/Test-Motions.ps1" @test -Group Pilots
$modules = & "$m/Test-Modules.ps1" @test
$export = & "$m/Export-Roles.ps1" -Workspace $work -ClientResources "$work/Build/ClientResources" -GameDir $game -Editor $editor
$clientLog = Join-Path $export 'ClientBuild.log'
& "$sdk/Tools/BuildClient.ps1" -SkipUnity -CoreOnly -GameDir $game -Editor $editor *> $clientLog
$receipt = @(Select-String -LiteralPath $clientLog -Pattern '^P5 workshop preview \| (.*[.]zip) \| SHA256')
if ($receipt.Count -ne 1) { throw "Check $clientLog for the client package" }
$clientZip = $receipt[0].Matches[0].Groups[1].Value
```

`Import-Roles.ps1` 返回本次独立的 `SDK/Build/Unity6-*` 目录。模型、先行角色与扩展分别运行，防止一次编辑器的缓存或生成文件影响其他批次。握持测试涵盖每个角色在 30、60、120 Hz 下的五档强度。导出会验证每个独立包，使用隔离数据验证注册与发现，并构建本次检查所需的测试程序。

### 检查独立工程并打包

`SourceProject.py` 从 SDK 校验清单、8 个扩展项目和实际编译采用的资源创建编辑工程及相邻 ZIP。使用短路径并保持新解压目录原样，先由测试脚本校验所有成员，再启动 Unity。下列输出目录每轮新建。

```powershell
$run = [guid]::NewGuid().ToString('N').Substring(0,10)
$project = Join-Path $sdk "Build/S-$run"
$release = Join-Path (Resolve-Path './RolePacks/Output').Path "SPT5-20Roles-$run"
python -B -X utf8 "$m/SourceProject.py" $work archive "$project.zip" $project
if ($LASTEXITCODE) { throw 'Source project failed' }
$projectSha = (Get-FileHash -LiteralPath "$project.zip" -Algorithm SHA256).Hash
$rebuilt = & "$m/Test-SourceProject.ps1" -Workspace $work -Project $project -ArchiveSHA $projectSha -GameDir $game -Editor $editor
$publish = @(
    '--workspace', $work, '--export', $export, '--project', $project, '--client', $clientZip,
    '--project-sha', $projectSha, '--rebuilt', $rebuilt, '--pilots', $pilots,
    '--models', $models, '--modules', $modules, '--grip', "$work/Grip.log",
    '--output', $release
)
python -B -X utf8 "$m/Publish.py" @publish
if ($LASTEXITCODE) { throw 'Publish failed' }
$manifestSha = (Get-FileHash -LiteralPath "$release/SHA256SUMS.txt" -Algorithm SHA256).Hash
$local = @{ Release = $release; GameDir = $game; ManifestSHA = $manifestSha }
$proof = & "$m/Test-LocalPackage.ps1" @local
Get-Content -LiteralPath "$proof/Plan.json"
```

- `Test-SourceProject.ps1` 会重新生成公共渲染资源、构建并测试 8 个扩展、检查 Unity 工程和重新编译 20 组资源。20 个展示模型和 80 个宿主与本轮编译基准逐字节比对，佩丽卡专属动作与原收据比对。安装包采用前述两个先行展示包。
- `Publish.py` 把动作测试和编译收据与每个角色的最终文件摘要关联。只更新可编辑工程时，可用 `--installed-archive` 指向已经安装的同批整包。工具仍会检查全部成员及其摘要。
- `Test-LocalPackage.ps1` 只在 SDK 下创建隔离副本，组合新版客户端、本机已有的 API 与服务端做注册、发现、缩略图和扩展测试，核对将要新增与替换的文件。必须使用自己的可信构建和当次导出生成的扩展 DLL。跨会话复核时请使用发布时保存的清单摘要。

### 可选安装与验收

在确认安装计划并关闭客户端和服务端后，且游戏与 SDK 在同一卷上，可执行 `& "$m/Deploy-LocalPackage.ps1" @local -Apply`。省略 `-Apply` 只验证。安装器复查目标和版本，保留 `SDK/Build/RoleBackup-*` 内的原件、计划和操作记录，逐文件替换并回读。仅处理清单内的角色、角色扩展、缩略图、配套 CharacterBridge.dll 和随附说明。遇到错误会尝试撤回本次已写入且未被其他程序更改的文件，需保留备份和失败日志。再次运行只读检查应显示新增与替换均为零。

离线证据见 `Proof/registration.json` 与 `Proof/<ID>`。实机验收仍需检查总览、加载界面旋转、第一人称握持、第三人称、室内外光照、挂点和动作。原模型没有提供的可选表情通道逐项列于 `Roles.json`。全部测试均无需自动启动游戏或使用真实玩家档案。
