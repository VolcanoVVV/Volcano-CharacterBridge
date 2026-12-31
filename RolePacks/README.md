# Volcano-CharacterBridge 角色扩展

本目录公开 8 个随角色包安装的 BepInEx 客户端扩展，供开发者查看角色的动态骨骼、衣物、装备和交互实现。

| 角色 | 源码 |
| --- | --- |
| 鉴定师 | [Appraiser](Appraiser) |
| 达妮娅 | [Daniya](Daniya) |
| 伊芙琳 | [Evelyn](Evelyn) |
| 安魂曲 | [Lacrimosa](Lacrimosa) |
| 荧 | [Lumine](Lumine) |
| 露希尔 | [Luxier](Luxier) |
| 佩丽卡 | [Perlica](Perlica) |
| 伊冯 | [Yvonne](Yvonne) |

按[仓库构建说明](../README.md)设置环境变量，执行 `./Build.ps1 -WithRoles`。已完成完整资源构建后可加 `-SkipUnity`。所有项目声明对 `com.volcano.characterbridge` 的运行时依赖。Daniya 的 Physics.json 是编译需要的物理控制定义。

## 选择扩展入口

基础角色和可携带的参数优先留在配方中。要给已有柔体滑块绑定六个本机弹簧参数，参考[伊冯项目](Yvonne/Role.csproj)的 `ApiOnly`、[本机注册](Yvonne/Module.cs)和[释放](Yvonne/Entry.cs)。它编译时仅需要加载器和公共 API。其他七个插件仍需要核心 DLL 的网格、装备、姿态等入口。为游戏启动前的本机扩展编写代码，模型包只能携带数据。

`CharacterBridge.API` 1.3.0 新增 `RoleExtensions.Version == 1`，程序集标识沿用 1.0.0.0。客户端核心和 API 必须取自同一次构建。新伊冯需要这对文件，原有伊冯仍走旧入口。两版同名插件只能选一个。

1. 在 BepInEx 主线程的 `Load` 阶段、首次创建角色之前，用 `RegisterSprings` 提交 1 至 32 项不可变预设，保存返回的 `IDisposable`。角色 ID 忽略大小写，滑块 ID 和前缀精确匹配。未匹配的滑块保持原行为。ID 匹配范围同时覆盖旧 `RoleModule`。
2. 物理节名以字母开头，使用英文字母、数字、下划线和连字符，最多 64 字符。同一角色内滑块和节名分别唯一，避开核心配置节。只为匹配的实例创建独立配置，既有 `Chest.Yvonne` 键不变。参数含义与范围见[公共输入](../SDK/API/RoleExtensions.cs)和[工坊绑定](../SDK/Client/RoleBindings.cs)。
3. `Unload` 时释放注册，重复释放安全。退出会话也会注销。本接口只管注册与创建时的预设，不会热替换已生成的骨架。改动后重新加载会话。缺少插件时，数据包应可用基础配置运行。
4. 按[兼容检查](../docs/architecture/耦合审计.md)核对旧 DLL、依赖、两个滑块的独立最小值、最大值、复原与重复卸载。Unity 编辑器不加载玩家 DLL，编辑器分支与玩家分支共用默认值。

## 玩家安装

将对应角色的 ZIP 解压到游戏根目录。若使用专属扩展，归档会同时写入以下两个位置。

- `SPT_Runtime/user/mods/CharacterBridge.Server/Roles/<ID>/` 存放角色数据与资源。
- `BepInEx/plugins/CharacterBridge/Roles/<ID>/` 存放本角色的 `LocalRole.<ID>.dll` 和许可文件。角色包不包含核心、共享服务端或舞蹈插件。

曾经安装过合集的玩家，请先关闭游戏，将插件目录下旧的同名 DLL 移到扫描目录之外，避免根目录和角色子目录同时加载。卸载时移出该角色对应的两个目录。多人使用时每台客户端都要安装对应扩展，SPT 资源分发不会自动安装 BepInEx 插件。

## 制作与批量重打包

- 登记表为 [RoleExtensions.txt](../SDK/Tools/RoleExtensions.txt)。新增专属项目时将 ID 按大小写登记，项目路径为 `RolePacks/<ID>/Role.csproj`。普通角色无需扩展。
- 在仓库根执行 `./Build.ps1 -WithRoles`，并对照[角色制作指南](../docs/roles/README.md)准备角色数据。专属 DLL 需与框架一起验证。`Kit.ps1` 中历史制作子命令已经停用。
- 已有公共服务端角色数据时，可以从仓库根执行以下命令。先按主说明构建一次核心并设置 CB_GAME 和 CB_UNITY。

```powershell
./SDK/Tools/New-RolePackages.ps1 -RolesDirectory 'D:\Staging\CharacterBridge.Server\Roles' -Id Appraiser,Lacrimosa
```

输出在 `SDK/Build/Characters/<时间戳>/`，每个 ID 一个 ZIP。脚本核对注册 ID、资源清单、扩展路径和本地编译文件的 SHA-256，并为这一批归档生成校验清单。扩展只从本地项目的 Release 输出读取。禁止将 DLL 放在角色模板和服务端数据目录。

本目录保留原来的[非商业使用许可](LICENSE.md)。模型、贴图、语音和动作文件没有随源码发布。
