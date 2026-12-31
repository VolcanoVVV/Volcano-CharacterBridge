# Dance 与独立动作模块 · 0.9.0 开发验证版

[客户端与服务端](../../docs/runtime/README.md) · [UEAnim 制作](../Tools/UEAnim/README.md) · [离线与实机验收](../../docs/qa/README.md)

适用 SPT 5.0.x 正式版、Unity 6000.5.7f1、CharacterBridge.Server **2.1.0** 和同版 Core、Dance。当前覆盖单机。4.1.6 的 Fika 与跟跳说明保存在[历史分支](https://github.com/VolcanoVVV/Volcano-CharacterBridge/blob/4.1-legacy/SDK/Docs/Dance.md)。

## 玩家装一支舞

1. 先退出客户端和服务端，备份插件、配置、动作和配套角色。安装一次公共服务端与 Core、API 和 Dance。源码构建用 `./Build.ps1 -WithDance -Unified`，需要本地角色扩展时加 `-WithRoles`。合包位于当次 `SDK/Build/Packages/*/Install/`。模型和动作文件单独取得。
2. 将要使用的**一个**动作 ZIP 按内部路径解压到测试游戏根目录，保留许可。已有展开版时只取相应的 `.bundle` 和随附声明。压缩包、编辑器、作者目录和 DLL 都不放进动作目录。
3. 重启服务端，再启动客户端。按住 **N** 点 **R**，在仓库搜动作名称或轨道名，拖到槽位。**加入一支兼容的舞，仓库多一项**。已有轮盘保持原布局。按住 N 滚轮翻页，再次点正在播放的动作可停止。左 Ctrl + F11 管理镜头、注视、装备隐藏、表情策略、预览和音量。
4. 更新或下架时先退出两端。备份后替换同名文件，或将其移到服务端模组扫描范围外，重新启动两端。保留其他动作与角色目录。不要在运行中改写文件。

```text
BepInEx/plugins/CharacterBridge/
  CharacterBridge.dll
  CharacterBridge.API.dll
  Dance/CharacterBridge.Dance.dll
  Dance/Travel/                         可选的旧动作位移
SPT_Runtime/user/mods/CharacterBridge.Server/
  CharacterBridge.Server.dll
  Roles/<ID>/                           可选的角色数据
  bundles/characterbridge/actions/
    dance-studio-011.bundle             一支舞
    dance-studio-012.bundle             另一支舞，可独立移除
```

动作目录只读**直属文件**。共享服务端按键向 SPT 登记，无需给每支舞配服务端 DLL、独立的顶层 CB-Actions 目录或一份需要合并的 bundles.json。角色导出器自带的 `Roles/<ID>/bundles/characterbridge/actions/<id>.bundle` 仍跟随角色包管理。服务端不能代装客户端插件。

## 作者从轨道导出

有自制的 UEAnim 时走[独立制作器](../Tools/UEAnim/README.md)。有动作工程时，从仓库根用 PowerShell 7 执行以下命令。`CB_UNITY` 指向已激活的 Unity 6000.5.7f1 编辑器。导出不需要运行游戏或服务端。

```powershell
$src = 'D:\MyMoves\studio'
./SDK/Tools/New-ActionPack.ps1 -Pack studio -SourceDirectory $src
./SDK/Tools/New-ActionPack.ps1 -Pack studio -SourceDirectory $src -ActionId 11
```

第一行构建命令从同一份源清单生成多个**各自独立**的 ZIP。第二行只重建编号 11。默认源路径为 `SDK/ActionPacks/<slug>/`，可指定已有工程的 `Sources/`。标识使用 1 至 48 位小写字母、数字、连字符和下划线，首位字母或数字，避开设备名。建议带作者前缀，确定后不要改名。

最小源清单 `Emotes.json` 如下。还需同目录的 `*.motion`，里面必须有名为 `First` 与 `Second` 的真实 TCB1 轨道，单独复制清单不能生成动作。

```json
{
  "profile": "*",
  "items": [
    {"id": 11, "name": "第一支", "clip": "First", "icon": "dance"},
    {"id": 12, "name": "第二支", "clip": "Second", "icon": "dance"}
  ]
}
```

- 编号范围 1 至 254，单份清单内编号和轨道名分别唯一。0 留给停止。优先从 10 起找空号，保留原作品编号。旧 SideBeat 已退役。
- 一份轨道文件可以包含多个记录。导出时按轨道取出原始样本，并带上同名加 `_Face` 的匹配表情。两者帧数和时长应一致，表情通道以 `_pose` 结尾，权重 0 至 100。可选 `audio` 与 `intro` 必须指向自有或有权分发的 `Audio/` 直属 WAV 或 OGG。未指定就不带声音。动作自己的道具用下文的 `props` 描述。
- 普通动作对骨架兼容的角色共享，纯表情需要可映射的形态键。私有待机以 `characterIdle` 或约定的待机名识别，`profile` 填实际角色 ID。普通动作与待机可在一个作者清单中共存。私有待机只对指定角色显示。
- 每轮独立输出至 `SDK/Build/Books/<slug>/<批次>/`，包含 `Modules/`、同名 ZIP、`SHA256SUMS.txt` 与构建日志。Unity 逐包回读，检查无外部依赖、单项清单、通道和原始字节。改编号、包标识或轨道名会影响已保存的绑定。

## 在一支舞里带道具

下面是一条替换 `items` 中单个元素的示例。准备好轨道 `First`、`Props/lantern.meshdata` 和 `Props/lantern_D.png`。删去 `props` 就能单独测试动作。加入 `animated: true` 时再提供 `Props/left_lantern.curves`。

```json
{
  "id": 11, "name": "提灯", "clip": "First", "icon": "dance",
  "props": [
    {"key": "left_lantern", "model": "lantern", "mount": "hand_l",
     "parents": [], "textures": ["lantern_D.png"], "animated": false}
  ]
}
```

| 字段 | 约束与用途 |
|---|---|
| `key` 与 `model` | 每项动作最多 12 个道具。用 1 至 96 位英文字母、数字、下划线或连字符，避开设备名。实例键在该动作中忽略大小写唯一。复用同一模型时拼写、父级表和纹理集合必须一致，曲线可各自不同 |
| `mount` 与 `parents` | 可选 `hand_l`、`hand_r`、`scene`、`floor` 或 `hands`。双手挂点使用关节 8 和 9。零起始的父级表最多 256 项，根填 -1，禁止环。没有关节填空数组 |
| `textures` | 最多 11 个直属 PNG 文件名，不带路径。后缀 `_D` 和 `_CL` 二选一，其他槽为 `_N`、`_E`、`_S`、`_M`、`_CS`、`_DFL`、`_DFLC`、`_STT`、`_Highlight`、`_FX`。同槽只能出现一次。导入固定为 2D，最长边上限 1024。主色和发光使用 sRGB |
| `animated` | 布尔值。开启时按实例键读曲线。网格始终按模型名读取。缺文件、骨骼数不符、槽冲突或回读时丢失道具都会中止导出 |

这套中间格式使用小端序，整数和浮点各四字节，轴与通道类型各一字节。自制转换器可对照[读取器](../Unity/Assets/Editor/ActionPropSource.cs)和[最小测试](../Tests/Dance27/ActionPropSourceTests.cs)。

- `.meshdata` 依次为顶点数、三角形索引总数、蒙皮关节数。逐顶点写位置 3、法线 3 和 UV 2 个浮点。有蒙皮时每点追加四个有效关节索引和四个非负归一化权重。末尾是全部三角形索引和每个关节 16 个浮点的 Unity 列主序绑定矩阵。静态网格关节数填 0。
- `.curves` 先写通道数。每个通道写关节索引（-1 表示 origin）、ASCII 字符 `p`、`q` 或 `s`、轴索引（xyzw 从 0 起，仅四元数允许 w）、关键帧数和一系列秒数与值。时间在 0 到 120 秒内严格递增，每通道 1 至 7201 帧。拒绝非有限值、重复通道和尾部多余字节。

[导出器](../Unity/Assets/Editor/ActionProps.cs)与[道具 Shader](../Unity/Assets/ActionProp.shader)仅服务单个动作。请在该处处理材质槽，在 Dance 的 `PropView` 检查挂载、采样与退出回收。角色 Portrait、角色专属画风和 Core 均无需修改。

## 迁移 5.0 测试目录里的旧动作库

关闭两端，保留旧目录全套备份。找出原目录下 `bundles/characterbridge/actions/cb-actions-<slug>.bundle`，用原文件名和对应标识重新封装。例如已有 `cb-actions-studio.bundle` 时可执行

```powershell
./SDK/Tools/New-ActionPack.ps1 -Pack studio -UseBuiltBundle -BuiltBundle 'D:\MyMoves\cb-actions-studio.bundle'
```

`-UseBuiltBundle` 会原样保留整库。逐份核对原件与输出 `Modules/` 的 SHA-256。兼容此命名的 Unity 6000.5.7f1 和 2022.3.43f1 文件头，实际内容仍需回读。需要独立装卸时，优先用原清单、轨道和授权素材按前文重新导出。迁移前先对比不同库里同一个动作的编号、轨道、表情和附属资源。确认重复才选一个保留。

**只有旧成品时**，有一条范围很窄的[离线转换路径](../Tools/LegacyActions/Split-LegacyActions.ps1)。只用于可信且有权处理的 Unity 2022.3.43f1 Windows 通用动作库。要求标识至多 44 个字符、原件至多 64 MiB、包含类型树、一个 CAB 和一条资源流。容器必须为平铺结构，仅含 AssetBundle、TextAsset 和 AudioClip，每份轨道文件仅一条 TCB1，每项绑定已有音频。带道具、外部依赖、私有待机或其他格式时保留整库，或回到原工程重新导出。

准备 .NET 10、Unity 6000.5.7f1 和本地 WTT SDK 中的 `Packages/ca.bushtail.tarkov-asset-bundle-dumper/Editor/bushtail/Dependencies/BundleDumper.AssetsTools.NET.dll`。该可选工具只接受版本 3.0.0.0、SHA-256 为 `1DD19400A1E0FB2AB1C743FAAE86D515ABE6AC52E488555B01FF8235BBCD408F` 的副本。不要替换成同名近似库或跳过校验。玩家、正常导出和公共服务端均不依赖它。

```powershell
$old = 'D:\MyMoves\cb-actions-studio.bundle'
$tools = Join-Path $wttProject 'Packages/ca.bushtail.tarkov-asset-bundle-dumper/Editor/bushtail/Dependencies/BundleDumper.AssetsTools.NET.dll'
./SDK/Tools/LegacyActions/Split-LegacyActions.ps1 -LegacyBundle $old -BundleTools $tools
```

将 `$wttProject` 设为本地 WTT 的 Unity 工程根。工具在 `SDK/Build/Split-*/` 中按引用提取每项依赖，重排偏移与索引，核对轨道和编码流字节，另启 Unity 6 对照旧库。通过后只取该批 `Packages/` 下的 ZIP，核对 `SHA256SUMS.txt`。`cb-actions-studio-011.bundle` 仍标记原 Unity 版本，每个文件只有一项。不要分发工作目录、外部工具或无再分发许可的内容。

**升级前**备份旧轮盘与模组，把对应旧顶层模组和已迁移的整库移到扫描范围外。整库和它拆出的独立动作不可并装。不要将旧库改名为 `dance-*.bundle`，不要复用旧 DLL。拆分会产生新模块键，旧槽位和收藏可能需要在 N + R 中重绑。切回旧安装时先移出本次新增模块，再恢复原服务端、原插件和配置。

## 如何定位动作未出现

| 观察点 | 需要确认的内容 |
|---|---|
| 服务端 `Action bundles registered` | 文件直接放在约定目录。CB711 查根目录和链接，CB712 查文件名、UnityFS、长度与重复资源键 |
| 客户端 `Dance add-on ready` 和 `Verified` | Core 与 Dance 匹配，读取 SPT 返回的资源键和文件校验。Core 单独安装时不占用 N |
| `Action library ready` | 单模块只能有一个有效动作。坏包单独跳过。`travel=N` 表示恢复了 N 条位移 |
| `Wheel catalog` | 检查骨骼、私有待机、表情通道和剩余编号。冲突时按稳定顺序从 254 向下找未预留的空号，耗尽时跳过并记录。没有兼容动作就没有轮盘 |
| 轮盘有仓库条目但旧快捷位为空 | 8 页共 64 个槽，按账号保存在 `BepInEx/config/CharacterBridge/accounts/aid-<账号>/wheel.json`。模块键、轨道与动作签名共同标识新绑定。移除后原槽留空，恢复相同模块后重新识别。签名改变时需重新绑定。旧纯编号配置在能解析时迁移，第一次升级前应保持原库组合，打开并关闭轮盘保存，再增删模块 |

旧动作的水平位移可在编译时加 `-TravelDirectory $travel`。只打入通过格式、范围、闭环和哈希检查的 CBX 文件，使用原始单轨 SHA-256 逐条匹配。已包含水平位移的动作不叠加。此功能只改变展示模型。

## 独立回归

`./SDK/Tools/TestActionAuthoring.ps1` 用中性测试轨道验证导出、配套表情、道具、单项重建和非法输入。使用 `-Count 254` 验证作者清单上限。添加 `-VerifyServer` 会运行 SPT 5 组件与客户端清单检查，需要 `CB_GAME` 和 .NET 10。

有可信的成品时，用 `TestActionMigration.ps1` 比较旧库和从它导出的完整一组模块。`TestActionModules.ps1` 接收选定的单项文件路径数组和角色配置 JSON 文件路径数组，检查同驻、可见范围和逐项撤回。没有 CBX 时省略 `-TravelDirectory`。

```powershell
./SDK/Tools/TestActionMigration.ps1 -LegacyBundle $old -ModuleDirectory $modules -TravelDirectory $travel
$files = @(Get-ChildItem -LiteralPath $modules -File -Filter '*.bundle' | ForEach-Object FullName)
./SDK/Tools/TestActionModules.ps1 -Bundles $files -Profiles $profiles -TravelDirectory $travel
```

转换工具已对旧格式的独立文件自动执行 `-LegacySingles` 对照。手动重验此类文件时带同一参数。

只有骨架 JSON 时，以上测试无法判定纯表情动作。已有可信的角色测试副本时，把 `-Profiles` 换成 `-RoleFolders`，传入各个 `Roles/<ID>` 的目录路径。它会同时回读展示模型、面部网格、内置轨道和角色自己的动作库。可再用 `-SharedRenderer` 指向本批 Core 构建输出中的 `characterbridge-render.bundle` 核对材质契约。

```powershell
$folders = @(Get-ChildItem -LiteralPath $rolesDirectory -Directory | ForEach-Object FullName)
./SDK/Tools/TestActionModules.ps1 -Bundles $files -RoleFolders $folders -SharedRenderer $renderer -TravelDirectory $travel
```

`available` 包含一并带入的角色动作，`companionItems` 单列这些动作。`removalChecks` 仅统计本次传入且该角色能用的独立动作。真实隔离服启动、客户端画面和回退另验，详见[验收手册](../../docs/qa/README.md)。
