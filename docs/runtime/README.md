# 客户端与服务端维护手册

**适配范围**　面向 SPT 5.0.x 正式补丁。升级后先核对实际客户端加载器、服务端和配置，发布同一份 DLL 时执行[跨补丁验证](../qa/README.md)。

[交接首页](../README.md) · [AI 排查单](AI.md) · [模块界限](../architecture/界限.md) · [构建和交付](../qa/README.md)

## 一次角色显示经过哪些步骤

1. 公共服务器插件在 `Roles/<ID>` 读取角色声明、外观数据与 bundle 清单。[Registration.cs](../../SDK/SharedServer/Registration.cs) 负责登记与冲突处理。[Workshop.cs](../../SDK/SharedServer/Workshop.cs) 的 `/characterbridge/v1/workshop` 处理工坊请求、会话与选择写入。头、套装、上下装和手臂记录具有稳定关系。换装或更换语音可能写档，正式验证前备份。
2. [BridgePlugin](../../SDK/Client/IL2CPP/BridgePlugin.cs) 是 5.0 BepInEx IL2CPP 入口。它建立 [ClientSession](../../SDK/Client/IL2CPP/ClientSession.cs) 和主线程驱动。`LateUpdate` 进入会话更新，`OnGUI` 绘制面板。失焦、停用与销毁走不同入口。检查 [csproj](../../SDK/Client/CharacterBridge.csproj) 和 [运行时排除项](../../SDK/RuntimeItems.props)，不能仅凭同名 C# 文件推断已编入。
3. [SptContent](../../SDK/Client/Adapters/SptContent.cs) 对接 SPT 索引。[RoleDiscovery](../../SDK/Client/IL2CPP/RoleDiscovery.cs) 在会话内核对路径、CRC、长度、时间与版本。后台只碰托管索引和磁盘。Unity 对象留在主线程，销毁或取消后不接纳旧请求的完成结果。
4. [CharacterAsset](../../SDK/Unity/Assets/Runtime/CharacterAsset.cs) 与 [包契约](../../SDK/Unity/Assets/Runtime/PackageContract.cs) 把已知包变成可消费的模型、Profile、材质和能力集合。检查最低客户端、布局、必需/可选项与实际资源。`ModelOnly` 仍有四件宿主。原生角色未配成整套时不能强行匹配整身显示。
5. 菜单先查 [OverviewRuntime](../../SDK/Client/IL2CPP/OverviewRuntime.cs) 与 [PreviewStage](../../SDK/Client/IL2CPP/PreviewStage.cs)，玩家实例先查 [PlayerRoster](../../SDK/Client/IL2CPP/PlayerRoster.cs)、PlayerHands 和 BodyBindings。宿主骨架接收原生动画与装备，展示骨架保持原比例。相机提交前应消费这一次姿态，投影、动作、粒子或材料的覆盖在对应生命周期内恢复。
6. 实时肖像走 [PortraitPass](../../SDK/Client/IL2CPP/PortraitPass.cs) 等绘制入口。预烘焙图走 [PreviewCards](../../SDK/Client/IL2CPP/PreviewCards.cs)，按宿主键、模型指纹和图片摘要验证。二者可以独立失败。卸装、换装、退出或异常时检查原模型、变换、材质、相机、输入与暂存资源是否都归还。

### 首帧如何判断

[RoleReadiness](../../SDK/Client/IL2CPP/RoleReadiness.cs) 表示一项替换请求。`Loading` 和 `Bound` 会阻止切换窗口中的原生显示。`Ready` 表示请求已就绪，实际替换还由视图与相机路径接管。`MarkReady` 可以直接从 Loading 进入，不能强制把每个状态都当成必经帧。`Failed` 和 `Retired` 不再阻挡原生显示，已退役请求不能复活。

首帧闪现要记录「原生宿主可见 → 确认资源 → 完成绑定 → 首次目标相机提交 → 原生/展示恢复」各自的帧与实例。检查原生回调是否早于真实绑定、异步结果是否属于旧装备、上一角色是否被错误释放、同 ID 不同预览是否共用状态。增加固定等待时间无法证明竞态已解决。

## 操作与实际生效点

| 开发验证动作 | 应观察的变化 | 从哪里追 |
|---|---|---|
| 左 Ctrl + F11 打开工坊，拖动后关闭再打开 | 选项被保存、读回、消费和复原，输入焦点不泄漏 | WorkshopRuntime、WorkshopInput、StudioPanel、PortraitConfiguration、RoleBindings、ModuleParameters |
| 角色预览换装、切换语音 | 选择被服务器核验，刷新正确的本地视图，失败不留下假成功 | WorkshopOutfits、OutfitCatalog、SharedServer/Workshop、Compatibility 的变更通知 |
| 总览持枪、检视、枪模比例 | 原腕与展示腕跟同一动作，倍率在对应视图生效，切掉装备后原变换恢复 | OverviewMotion、PreviewGrip、WorkshopEquipment、HandContacts、WearableFit |
| 切换身体模式、第一人称和检查镜头 | 纯外观、视角跟随、完整身体的视点和交互后果分开核对 | PortraitConfiguration、PlayerSizing、PlayerHands、FirstPersonHands、PairedHands |
| 默认 V 进入本地检查视角 | 可用场景下，WASD 依据切换瞬间方向移动，右键拖动环绕，滚轮变距，再次触发或退出应恢复 | [ThirdPersonInspection](../../SDK/Client/ThirdPersonInspection.cs)、输入过滤、相机和可见性。先核对本机是否改键或冲突 |
| 启用独立 Dance，长按 N、滚轮换页、R 编辑 | 动作能启动、中断与复位，退出后不残留道具或相机。只有 Core 时无 Dance 轮盘 | [Dance 5.0 章节](../../SDK/Docs/Dance.md)、DanceSession、WheelController、ActionBus、DanceOrbit、ActionGrounding |
| 注视、眼球微动、眨眼、回弹分别开关 | 开关独立、无支持数据时有可解释的缺项 | [选配表](../roles/AI.md)、PortraitRoleSettings、FaceControls、PlayerEyes、OverviewGaze、CameraGaze |
| 同角色在藏身处、战局、夜视和热成像 | 观察设备和普通色彩分开，视图退出后不污染另一台相机 | PortraitConfiguration、PortraitStyle、SceneWeather、WorldEnvironment、Runtime/Portrait 与光照接收器 |

[4.1 工坊基线](../../WORKSHOP-4.1.md) 与 `TestWorkshopIndex.ps1` 以先行角色配置为样本，核对 424 个历史键。计数不表示 424 项都在当前检出中独立可用。每一项要有 **声明、显示条件、持久化、读取转换、运行时消费、关闭恢复** 六处证据。旧键可能被合并或改名。只有配置文件行、翻译字符串或控件截图不足以验收。

### 新装的舞在仓库里找不到

从[单动作手册](../../SDK/Docs/Dance.md)核对文件名和版本。沿 `Action bundles registered`、`Verified`、`Action library ready`、`Wheel catalog` 依次找首次缺失的一步。注册数按资源库计，仓库按当前角色能播放的动作计。原生角色、含专属待机的角色可以有不同结果。轮盘已分配的快捷槽与整个仓库也要分开检查。重新部署需退出两端，不能把扫描间隔当成安全热替换承诺。

一次只动一支舞，备份后移出对应的 `.bundle`，重启两端。它应从当前角色的仓库消失，原槽留空。恢复相同文件并重启后，旧收藏和槽位应回到同一动作。在整库与单项之间迁移时先移出旧库，模块键改变后可能要重绑。旧库与其单项混装会造成重复或占号。

人物动了但道具不见时，先查包中对应的 `Mesh_`、`Mat_` 和选配的 `Anim_`，再查 `PropView` 的挂点、手部骨骼、可见性与清理。用同角色的无道具动作做对照。只有旧库成品时，带道具的库应原样保留或从原工程导出。离线转换工具只接受指定的无道具旧格式，玩家端不用装该工具。

### 排查动作、镜头和装备

- **检视时枪浮空。** 对照原生腕、武器根、展示腕和枪的实际可见节点。原腕不动先查姿态提供者和回调命中，原腕动而展示腕不动查拷贝时机和晚写入，腕都动而道具不跟查挂点、尺度、归属与恢复。菜单、战局加载和真实玩家路径分别留证。IL2CPP 方法可能被内联或共享。找到 MenuPlayerPoser 的代理符号不能证明补丁实际执行。
- **手指比例异常。** 先查 `KIT HOST PASS` 和 `PMX_Rest`、`CBH1`，再查首三人称的静止姿态、前臂扭转、双手 IK、缩放次数与相机晚写。不同枪、空手和换弹测到极限。按原始骨长解释残差，避免靠手掌倍率掩盖。
- **第三人称或跳舞时一侧场景不见。** 锁住角色位置，分别转角色与转相机。保留原版场景对照，查 [PerfectCullingVisibility](../../SDK/Client/IL2CPP/PerfectCullingVisibility.cs)、动态物体可见性与 DanceVisibility 的持有和释放。检查实际相机是否被可见性查询采用、遮挡系统是否恢复。只从一张图不能断言具体是哪套剔除系统。禁止用全局永久关闭剔除作为角色修正。
- **世界中暗，舞蹈或菜单亮。** 固定同一光源、设备、机位和材质，分别记实际渲染器、相机、摄影棚覆盖、世界响应、场景曝光与遮挡。带 `UseWorldStudio` 的工作树中，它要求主世界可见光并满足藏身处或战局摄影棚开关。其他检出应查各自的条件，不能从版本号推断。只在一款画风出错再进入[着色手册](../shaders/README.md)。
- **跳舞原地踏步。** 核对动作本身的根或骨盆位移、被导出器消掉的水平曲线、Travel 补充数据与动作身份，再查展示位移和退出还原。视觉动作位移与真实玩家移动要分别记录。
- **头像亮、近景黑或等待后恢复。** 回到实际相机与就绪时间线。账号、总览、自定义、成就、PMC 与加载界面的对象可能不同。先查是实时视图、静态卡片还是原生回退，再对照同一角色第一次提交。不能假设原版主菜单必有角色视图。

## 可拆卸组件与开发中功能

- SDK 的 [公共 API](../../SDK/API/) 提供 Foundation 订阅、环境、动作响应和 Workshop 等扩展面。需要通用输入先查已有契约。局限于一个角色的装备和运动仍交给 RolePacks。本地配置、动作轮盘和服务端档案应分别备份。
- [Compatibility](../../SDK/Client/Compatibility/README.md) 负责外部适配。Freecam 的已知版本识别与原生 V 镜头分开。Menu Overhaul、LiveGearPreview、WTT 在有目标版本时分别复核。Fika 或 DanceFika 的旧工程目录不能证明 5.0 可用。`BuildClient.ps1` 当前会拒绝显式 Fika 依赖。
- **工作区观察项**。模型工坊、表情工坊、商人表现与环境光诊断在部分副本中另有 ModelWorkshop、ExpressionPanel、TraderVisit、AmbientObserver 等源文件。只有在目标检出存在且实际编入、触发、回收后才写成发行能力。见[文献分级](../reference/README.md)。
