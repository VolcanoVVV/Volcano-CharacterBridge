# Volcano-CharacterBridge

**5.0 开发入口**　[开发手册](docs/README.md) · [离线书](docs/index.html) · [模块界限](docs/architecture/界限.md) · [制作角色](docs/roles/README.md) · [AI 执行书](docs/AI.md)

**第一作者 / Lead author**　[VolcanoVVV](https://github.com/VolcanoVVV)　·　**开发版**　0.9.0 P5 Workshop　·　**目标环境**　SPT 5.0.x / EFT 1.3.5.48982

CharacterBridge 将 SPT 的原生动作映射到独立的角色展示骨架，支持菜单 Portrait、战局受光、工坊、表情和可选舞蹈。这里发布开发源码，模型与游戏资源自行准备。维护 SPT 4.1.6 时请切换到 [4.1-legacy](https://github.com/VolcanoVVV/Volcano-CharacterBridge/tree/4.1-legacy)，该分支保留对应代码、文档和构建方法。

## 先选择任务

| 要做什么 | 入口 | 会改动什么 |
|---|---|---|
| 构建或检查框架 | [SDK](SDK/README.md) · [构建与验证](VERIFY.md) | 本地构建副本与开发包 |
| 制作或增删一支舞 | [单动作安装与迁移](SDK/Docs/Dance.md) · [UEAnim 制作器](SDK/Tools/UEAnim/README.md) | 每个动作一个资源文件，按兼容性加入 N + R 仓库 |
| 用 PMX 或自制模型做角色 | [角色制作](docs/roles/README.md) · [制作卡](docs/roles/制作卡.md) · [选配清单](docs/roles/AI.md) | 角色工作区、配方与数据 ZIP |
| 新增画风或定位暗脸 | [画风指南](docs/shaders/README.md) · [运行时](docs/runtime/README.md) | 材质、画风或相机链路，按问题定位 |
| 评审依赖与发布范围 | [耦合审计](docs/architecture/耦合审计.md) · [验收](docs/qa/README.md) | 检查编译项、程序集、资源与部署边界 |
| 查迁移背景 | [5.0 移植计划](MIGRATION-5.0.md) · [资料索引](docs/reference/README.md) | 历史验证只适用于记录的版本 |

开发时打开 [CharacterBridge.slnx](CharacterBridge.slnx)。`Client` 包含 Core、API、Dance 和 `Roles/<ID>`，`Server` 包含共享服务端和动作工具入口。解决方案可用于源码导航与托管编译。安装包还需要 Unity 资源和组件检查，请用下方脚本生成。

## 5.0.x 补丁兼容

客户端和共享服务端都声明接受 `~5.0.0`，目标为 5.0 系列正式补丁。已对照 5.0.0 和 5.0.1。4.1、预览版和 5.1 不在范围内。EFT、Unity 或 interop 接口变化仍需重新验证。

面向多个补丁发布时用 **5.0.0** 的引用构建，再把同一个合包交给目标版本检查。若只在自己的 5.0.1 上开发，可直接引用 5.0.1。该产物可能要求较新的程序集。旧插件若提示 `com.sptushonka.custom 5.0.0` 依赖不匹配，退出游戏，备份并更新成套 Core 与 API，检查是否有重复插件。不要修改 SPT 的程序集或版本号。详见[跨补丁验证](docs/qa/README.md#跨补丁验证)。

## 从源码构建

使用 Windows x64、PowerShell 7、.NET 10 SDK 和 Unity **6000.5.7f1**。`CB_GAME` 指向已初始化 BepInEx 及 IL2CPP interop 的 SPT 5.0.x 正式版根目录，`CB_UNITY` 指向该版本的 Unity.exe。制作角色另需 Blender，见[角色制作环境](docs/roles/README.md)。先审查信任的源码，再在干净检出根目录运行。

```powershell
./Build.ps1 -WithDance -WithRoles
./docs/tools/Test-ModuleBoundaries.ps1
```

默认 `./Build.ps1` 生成核心和共享服务端，`-CoreOnly` 省去服务端。`-WithDance` 另出舞蹈包，`-WithRoles` 编译登记的角色扩展，角色模型需另行制作。结果在 `SDK/Build/Packages/` 下。生成包不会安装到游戏。首次构建请让 Unity 生成资源，`-SkipUnity` 只复用已验证且匹配的输入。

希望一次安装所选模块，可运行 `./Build.ps1 -WithRoles -WithDance -Unified`。原有分包保留，另在本次构建的 `Install/` 生成校验过的合包。`-Unified` 只合并所选组件，不收集本机模型、动作、账号或缓存。`-WithRoles` 在合包中放入登记的八个本地扩展和各自许可。只需要个别扩展时用相应的单角色包。通用许可在包根 `CharacterBridge-Licenses/` 单独保留。

客户端统一装入 `BepInEx/plugins/CharacterBridge/`，服务端统一装入 `SPT_Runtime/user/mods/CharacterBridge.Server/`。从旧版升级前退出两端，先备份。旧的 `CharacterBridgeRoles` 与 `CharacterBridge.Dance` 目录应连同旧 DLL 移出插件扫描范围，不能让加载器同时发现两版。保留自备的位移数据、配置和原件。目录、回退和逐项核验见[模块界限](docs/architecture/界限.md)。

## 添加一个动作

安装一次共享服务端 2.1.0 和同版客户端 Core、API、Dance。关闭两端，将取得的单支动作 ZIP 解压到测试游戏根目录。服务端只增加 `SPT_Runtime/user/mods/CharacterBridge.Server/bundles/characterbridge/actions/dance-<标识>-<编号>.bundle`，许可随包保留。重启两端，按住 N 点 R 查看兼容动作。无需再创建一组顶层 CB-Actions 目录。下架前备份并移出该文件，其他作品可保留。

作者有一份多动作源清单时，执行 `./SDK/Tools/New-ActionPack.ps1 -Pack studio -SourceDirectory $src -ActionId 11` 可独立重建第 11 号，省略 `-ActionId` 则每项各导出一个 ZIP。轨道、表情、道具与选配音频随单项保存。只有旧成品时可原样迁入整库，符合特定格式的 Unity 2022 旧库也能离线拆分。原库与拆出的模块不可并装。详见[动作手册](SDK/Docs/Dance.md)。

## 使用与限制

P5 Workshop 仅供开发验证。账号选择、自定义和总览已确认 Portrait 实机显示。按 **左 Ctrl + F11** 打开角色工坊。新配置默认开启总览绑定，沿用旧配置时请检查「诊断 → 总览绑定」。切换套装或语音会写入服务端档案，请先备份。P5.1 至 P5.8 已完成离线回归。战局已验证达妮娅第一人称相机提交和正常离场释放。环境设备、语音及可选 [Dance](SDK/Docs/Dance.md) 等待[合并实机验收](VERIFY.md#p58--离线回归与合并实机验收)。验证包与旧版共用插件 GUID，请在独立的 5.0 测试环境使用。[4.1.6 源码快照](https://github.com/VolcanoVVV/Volcano-CharacterBridge/tree/fd2d39a0b66a05e521c6339158fd0f140eb9e8c9) 可从历史提交获取。

进入工坊前先读[运行与排查](docs/runtime/README.md)。具体的角色包与扩展位置见 [RolePacks](RolePacks/README.md)。5.0 主线尚未提供 Fika 联机包。实机观察需注明客户端、角色包、视角和画质，离线测试的范围见[验收手册](docs/qa/README.md)。

## 战局光照 3.5.1

统一受光现在分别处理太阳直射、天空漫射和局部灯。白天经过屋檐或单墙阴影时，角色根据当前位置可见的天空保留颜色。日间漫射默认 0.75，檐下开口检测默认开启。3.4 角色包可以继续使用。开启光照面板后按左 Ctrl + F4，可对照旧响应、单项和组合。详见[诊断与采样](SDK/Docs/战局受光与自阴影.md)和[验证范围](VERIFY.md)。

[战局受光与自阴影 3.4](SDK/Docs/战局受光与自阴影.md)改善曲面明暗交界的方格，在有材质标注的角色上调节白顶灯和彩色局部灯。实验性夜空色调默认关闭。左 Ctrl + F6 打开光照面板，左 Ctrl + F5 临时切回 3.3 对照。

## 署名和许可

Copyright © 2026 VolcanoVVV。[角色扩展](RolePacks/LICENSE.md)沿用独立的非商业使用许可。框架与 SDK 源码使用 [GNU GPL v3.0](LICENSE)，版本限定为 **GPL-3.0-only**。分发修改版时，请按许可证要求提供相应源码。项目署名见 [AUTHORS.md](AUTHORS.md)。第三方组件和改编代码的来源见 [THIRD_PARTY.md](THIRD_PARTY.md)。本项目不隶属于游戏开发商。源码仓库不提供游戏程序集、第三方模型、角色贴图、动作或音乐，使用相关素材请单独取得授权。
