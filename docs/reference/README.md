# 原始资料索引

[交接首页](../README.md) · [AI 取证次序](AI.md) · [外层工作区](工作区.md)

**先按任务读新手册，需要历史依据再回原文。** 主线索引对应本次 5.0 检出。SPT 4.1.6 的旧操作和维护资料随 [项目首页](../../README.md)所列的 `4.1-legacy` 分支 保存。5.0 保留的历史参考用于对照当时的参数、假设和失败案例。冲突时以当前源码、实际编入的文件和同版本实物为准。

整理时登记 135 份已有资料。135 份带链接的文件均纳入版本控制，其余 0 份为可选本地稿。范围包括 Markdown、HTML、文本、许可和少量协议输入与锁。JSON、代码和原模型按各章的工作流引用。跨模块问题先查[耦合审计](../architecture/耦合审计.md)。

## 第一次接手与版本判断

[先看界限](../architecture/界限.md)和[验收分级](../qa/README.md)。入口描述的是目标与历史，本机运行情况另查进程和包。

| 原路径 | 类别 | 用途与容易出错的地方 |
|---|---|---|
| [README.md](../../README.md) | 入口 | 5.0 构建、使用限制、旧分支和许可 |
| [MIGRATION-5.0.md](../../MIGRATION-5.0.md) | 计划 | 迁移阶段、早期验收状态与限制 |
| [DEVELOPMENT-ROADMAP-5.0.md](../../DEVELOPMENT-ROADMAP-5.0.md) | 计划 | 后续优先级建议，不能代替实装清单 |
| [VERIFY.md](../../VERIFY.md) | 验证 | 按阶段找已有脚本、硬件条件与历史实测范围 |
| [PERFORMANCE-5.0.md](../../PERFORMANCE-5.0.md) | 验证 | 性能记录与采样依据。复测时控制机位与人数 |
| [FRAME-REVIEW-20261226.md](../../FRAME-REVIEW-20261226.md) | 调查 | 一次帧级排查的样本和局限，先核对版本 |
| [WORKSHOP-4.1.md](../../WORKSHOP-4.1.md) | 基线 | 4.1 工坊选项索引。定位旧选项时再查 5.0 消费者 |
| [SDK/README.md](../../SDK/README.md) | 入口 | SDK 目录、开发与交付信息，按本检出检查命令 |
| [SDK/SHA256SUMS.txt](../../SDK/SHA256SUMS.txt) | 清单 | 副本输入及校验值。更新前先验收相应输入 |
| [SDK/Unity/ProjectSettings/ProjectVersion.txt](../../SDK/Unity/ProjectSettings/ProjectVersion.txt) | 清单 | 核对实际编辑器版本和 revision |
| [SDK/Docs/Verification.md](../../SDK/Docs/Verification.md) | 历史 | 早期制作工具的测试样本与当时结论 |
| [SDK/Docs/中文接手指南.md](../../SDK/Docs/中文接手指南.md) | 入口 | 从 5.0 检出、模块定位到验收交接 |
| [SDK/Docs/工作区清理.md](../../SDK/Docs/工作区清理.md) | 维护 | 注册夹具与临时数据，外层工作区另查维护约定 |

## 维护者、接口与可选组件

[运行时路线](../runtime/README.md)说明实际生产者与释放点。旧接口版本号不代表当前的 SPT 版本。

| 原路径 | 类别 | 用途与容易出错的地方 |
|---|---|---|
| [SDK/Docs/Foundation1.md](../../SDK/Docs/Foundation1.md) | 入口 | 框架职责与旧版接口说明的分界 |
| [SDK/Docs/FoundationMaintenance.md](../../SDK/Docs/FoundationMaintenance.md) | 维护 | 接口维护、测试与兼容思路 |
| [SDK/Docs/Environment1.md](../../SDK/Docs/Environment1.md) | 接口 | 环境输入、独立画风的使用场景 |
| [SDK/Docs/EnvironmentMaintenance.md](../../SDK/Docs/EnvironmentMaintenance.md) | 维护 | 环境契约变更与复测 |
| [SDK/Docs/Compatibility1.md](../../SDK/Docs/Compatibility1.md) | 接口 | 升级、插件引用和回退边界 |
| [SDK/Docs/CompatibilityMaintenance.md](../../SDK/Docs/CompatibilityMaintenance.md) | 维护 | 兼容层的边界和演进 |
| [SDK/Client/Compatibility/README.md](../../SDK/Client/Compatibility/README.md) | 入口 | 本检出的第三方适配隔离规则。核对实际编译项目 |
| [SDK/Docs/Independent.md](../../SDK/Docs/Independent.md) | 专题 | 共享服务端、隔离注册与语音数据示例 |
| [SDK/Docs/Dance.md](../../SDK/Docs/Dance.md) | 专题 | 5.0 Dance 安装、动作资源依赖、升级与回退 |
| [SDK/Tools/UEAnim/README.md](../../SDK/Tools/UEAnim/README.md) | 工具 | 特定动作工具链。另核来源、骨架、位移和使用范围 |
| [TRADER-VISIT-RESEARCH.md](../../TRADER-VISIT-RESEARCH.md) | 调查 | 商人访问研究。未证实的触发点不当作稳定 API |
| [SDK/Docs/工坊与预览操作.md](../../SDK/Docs/工坊与预览操作.md) | 操作 | 预览和工坊界面用语，确认本地键位 |
| [SDK/Docs/角色工坊.md](../../SDK/Docs/角色工坊.md) | 历史 | 旧工坊、输入及舞蹈选项演变 |
| [SDK/Docs/ModelWorkshop.md](../../SDK/Docs/ModelWorkshop.md) | 工具 | 模型工坊测试流程，核对实际组件是否随附 |

## 制作源、表单和映射

[角色手册](../roles/README.md)提供从零验证过的命令，[选配执行书](../roles/AI.md)说明先问什么。旧版页面中的打包命令不宜直接套用。

| 原路径 | 类别 | 用途与容易出错的地方 |
|---|---|---|
| [SDK/Docs/角色制作实战.md](../../SDK/Docs/角色制作实战.md) | 专题 | 制作路线与历史标定、材质和物理经验 |
| [SDK/Docs/AI角色制作工作流.md](../../SDK/Docs/AI角色制作工作流.md) | 专题 | 新执行书的选配入口与逐槽复核方法 |
| [SDK/Docs/UnitySDK速用指南.md](../../SDK/Docs/UnitySDK速用指南.md) | 入口 | 按现有输入选择 Unity 6 制作路线 |
| [SDK/Guide.md](../../SDK/Guide.md) | 专题 | 双骨架、材质、独立回读和常见错误 |
| [SDK/Guide.html](../../SDK/Guide.html) | 页面 | 由 SDK/Guide.md 生成的八章离线指南 |
| [SDK/开始制作.html](../../SDK/开始制作.html) | 页面 | 5.0 独立制作副本的逐步命令，注册测试可选 |
| [SDK/Mapping.html](../../SDK/Mapping.html) | 页面 | 映射编辑器。保留原 JSON 和导出后的差异 |
| [SDK/表演编辑器.html](../../SDK/表演编辑器.html) | 页面 | 表演编辑器。确认写入文件与对应角色 ID |
| [SDK/Author/UMT/README.md](../../SDK/Author/UMT/README.md) | 上游 | 随附 MMD 工具的用途与依赖，不能替代 SDK 映射 |
| [SDK/Docs/PMX透明材质.md](../../SDK/Docs/PMX透明材质.md) | 专题 | 透明面片排序、边缘与前后面排查 |
| [SDK/Docs/Notes/SDK-SilkSoftBody.md](../../SDK/Docs/Notes/SDK-SilkSoftBody.md) | 专题 | 丝绸与软体材料笔记，先核是否有相应运行时 |
| [SDK/Unity/Packages/com.naelstrof.jigglephysics/README.md](../../SDK/Unity/Packages/com.naelstrof.jigglephysics/README.md) | 上游 | JigglePhysics 组件说明，与角色配方分层使用 |

## 骨架、装备、表情与预览

[故障定位表](../runtime/README.md)分开看宿主、展示和手持物。[制作卡](../roles/制作卡.md)记录实际启用项。

| 原路径 | 类别 | 用途与容易出错的地方 |
|---|---|---|
| [SDK/Docs/预览首帧.md](../../SDK/Docs/预览首帧.md) | 历史 | 就绪状态和首帧的早期解决思路，现查 RoleReadiness |
| [SDK/Docs/身体适配.md](../../SDK/Docs/身体适配.md) | 历史 | 身体适配原理。联机段不表示已完成 5.0 兼容 |
| [SDK/Docs/通用装备适配.md](../../SDK/Docs/通用装备适配.md) | 专题 | 装备适配、挂点与恢复 |
| [SDK/Docs/手部接触与动作重定向.md](../../SDK/Docs/手部接触与动作重定向.md) | 专题 | 手部接触、手腕和动作重定向 |
| [SDK/Docs/原版与兼容骨架动作.md](../../SDK/Docs/原版与兼容骨架动作.md) | 专题 | 动作源兼容条件与骨架检查 |
| [SDK/Docs/动作接触校正.md](../../SDK/Docs/动作接触校正.md) | 专题 | 接触校正。分开验证原始轨迹与校正残差 |
| [SDK/Docs/动作惯性.md](../../SDK/Docs/动作惯性.md) | 专题 | 惯性响应、眨眼回弹与强度 |
| [SDK/Docs/本地物理参数.md](../../SDK/Docs/本地物理参数.md) | 专题 | 本地角色物理参数及调节案例 |
| [SDK/Docs/注视与动作恢复.md](../../SDK/Docs/注视与动作恢复.md) | 专题 | 注视、背负和动作退出后的状态 |
| [SDK/Docs/角色表演.md](../../SDK/Docs/角色表演.md) | 历史 | 表情与语义输入的早期约定 |
| [SDK/Docs/ExpressionStates5.md](../../SDK/Docs/ExpressionStates5.md) | 调查 | 表情状态取证与待机入口 |
| [SDK/Docs/ExpressionWorkshop.md](../../SDK/Docs/ExpressionWorkshop.md) | 工具 | 表情工坊测试项。先查实际版本是否含此页 |
| [SDK/Docs/眼部系统.md](../../SDK/Docs/眼部系统.md) | 专题 | 眼神动态与眼部材质各自的输入 |
| [SDK/Docs/目影2.0.md](../../SDK/Docs/目影2.0.md) | 专题 | 眼部层次和保护规则 |
| [SDK/Docs/眼部暗场与语音口型.md](../../SDK/Docs/眼部暗场与语音口型.md) | 专题 | 暗场眼部描边与语音口型交叉问题 |
| [SDK/Unity/Assets/EyeIndex.txt](../../SDK/Unity/Assets/EyeIndex.txt) | 清单 | 眼部资源索引，核对实际加载者 |

## 通用渲染、环境与测量

[画风手册](../shaders/README.md)区分公共能力、游戏画风与角色特例。光照实验必须标注实际版本。

| 原路径 | 类别 | 用途与容易出错的地方 |
|---|---|---|
| [SDK/Docs/ShaderStudio.md](../../SDK/Docs/ShaderStudio.md) | 工具 | 材质识别、自动分配与人工校准 |
| [SDK/Docs/专属Shader目录.md](../../SDK/Docs/专属Shader目录.md) | 索引 | 画风源目录与部分历史版本索引 |
| [SDK/Docs/二代游戏着色器.md](../../SDK/Docs/二代游戏着色器.md) | 专题 | 二代生成路径、语义与默认值 |
| [SDK/Docs/游戏着色隔离与制作复盘.md](../../SDK/Docs/游戏着色隔离与制作复盘.md) | 专题 | 游戏规则和生成依赖如何相互隔离 |
| [SDK/Docs/Render33.md](../../SDK/Docs/Render33.md) | 专题 | Render API 2 新画风接入方案。按当前注册点复核 |
| [SDK/Unity/ShaderSources/Host1/Portrait.shader.txt](../../SDK/Unity/ShaderSources/Host1/Portrait.shader.txt) | 冻结 | Portrait 宿主模板，改动涉及所有相关生成结果 |
| [SDK/Unity/ShaderSources/Host1/Toon.shader.txt](../../SDK/Unity/ShaderSources/Host1/Toon.shader.txt) | 冻结 | Toon 宿主模板，不承载单游戏规则 |
| [SDK/Unity/ShaderSources/Host1/lock.txt](../../SDK/Unity/ShaderSources/Host1/lock.txt) | 冻结 | 模板锁与输入校验，禁止为单角跳过 |
| [SDK/Docs/外轮廓与场景光照.md](../../SDK/Docs/外轮廓与场景光照.md) | 专题 | 共用轮廓、场景输入及失效条件 |
| [SDK/Docs/分区描线.md](../../SDK/Docs/分区描线.md) | 专题 | 分区描线与局部遮罩 |
| [SDK/Docs/通用透眉.md](../../SDK/Docs/通用透眉.md) | 专题 | 透眉方案。先确定角色遮罩与头发分片 |
| [SDK/Docs/RestV2.md](../../SDK/Docs/RestV2.md) | 专题 | 席德静止坐标与通道版本，核对旧网格 |
| [SDK/Docs/FaceScene.md](../../SDK/Docs/FaceScene.md) | 专题 | 方向脸影与室内响应 |
| [SDK/Docs/战局面部光照.md](../../SDK/Docs/战局面部光照.md) | 专题 | 战局中面部明暗的观察方法 |
| [SDK/Docs/表面雨水.md](../../SDK/Docs/表面雨水.md) | 专题 | 水膜、浸染和材质条件 |
| [SDK/Docs/雨水与光照模块.md](../../SDK/Docs/雨水与光照模块.md) | 专题 | 雨水模块与光照开关的配合 |
| [SDK/Docs/通用环境光与观察设备.md](../../SDK/Docs/通用环境光与观察设备.md) | 专题 | 观察设备和通用环境光输入 |
| [SDK/Docs/三场景光照.md](../../SDK/Docs/三场景光照.md) | 历史 | 三类场景的照明思路和历史行为 |
| [SDK/Docs/Lighting3.md](../../SDK/Docs/Lighting3.md) | 历史 | Lighting 3 的校准、实测与回退记录 |
| [SDK/Docs/Lighting31.md](../../SDK/Docs/Lighting31.md) | 专题 | 以正文为准，文件名与 3.2 内容编号有区别 |
| [SDK/Docs/AmbientP0.md](../../SDK/Docs/AmbientP0.md) | 调查 | 环境光观测，记录与回读限制 |
| [SDK/Docs/LightingCapture5.md](../../SDK/Docs/LightingCapture5.md) | 验证 | 光照采集的最小对照条件 |
| [SDK/Docs/战局受光与自阴影.md](../../SDK/Docs/战局受光与自阴影.md) | 专题 | 自阴影、局部光与檐下实测，检查 3.5 系列实际安装情况 |

## 各游戏画风与版本分岔

操作时按实际 renderer、版本、槽位与编译报告定位。章节名存在不等于当前模型启用该版本。

| 原路径 | 类别 | 用途与容易出错的地方 |
|---|---|---|
| [SDK/Docs/原神与异环.md](../../SDK/Docs/原神与异环.md) | 预设 | 原神与异环的材质角色和初始参数 |
| [SDK/Docs/星穹铁道风格.md](../../SDK/Docs/星穹铁道风格.md) | 预设 | 星穹铁道风格的二代通用入口 |
| [SDK/Docs/崩坏3二代材质.md](../../SDK/Docs/崩坏3二代材质.md) | 预设 | 崩坏 3 二代的材质区分与复测 |
| [SDK/Docs/鸣潮色调.md](../../SDK/Docs/鸣潮色调.md) | 鸣潮 | 色调控制与场景响应 |
| [SDK/Docs/鸣潮面部光影.md](../../SDK/Docs/鸣潮面部光影.md) | 鸣潮 | 脸影和校准历史 |
| [SDK/Docs/鸣潮Shader2.5.md](../../SDK/Docs/鸣潮Shader2.5.md) | 鸣潮 | 2.5 版制作路径与验收 |
| [SDK/Docs/绝区零渲染与物理.md](../../SDK/Docs/绝区零渲染与物理.md) | 绝区零 | 角色制作、风格与物理配合 |
| [SDK/Docs/绝区零3.0制作复盘.md](../../SDK/Docs/绝区零3.0制作复盘.md) | 绝区零 | 3.0 的制作经验和踩坑 |
| [SDK/Docs/绝区零Shader3.0.md](../../SDK/Docs/绝区零Shader3.0.md) | 绝区零 | 3.0 使用顺序 |
| [SDK/Unity/ShaderSources/Games/Endfield/Passes/FibreShell.shader.txt](../../SDK/Unity/ShaderSources/Games/Endfield/Passes/FibreShell.shader.txt) | 终末地 | 绒毛 Pass 源码，仅由对应画风的编译适配器载入 |
| [SDK/Unity/ShaderSources/Games/Zenless/3.0/Properties.txt](../../SDK/Unity/ShaderSources/Games/Zenless/3.0/Properties.txt) | 绝区零 | 3.0 属性声明，与对应生成代码核对 |
| [SDK/Docs/绝区零Shader4.0.md](../../SDK/Docs/绝区零Shader4.0.md) | 绝区零 | 4.0 脸影版本说明 |
| [SDK/Unity/ShaderSources/Games/Zenless/4.0/Properties.txt](../../SDK/Unity/ShaderSources/Games/Zenless/4.0/Properties.txt) | 绝区零 | 4.0 属性声明，不与 3.0 替换 |
| [SDK/Docs/终末地渲染.md](../../SDK/Docs/终末地渲染.md) | 终末地 | 早期材质工作室历史用法 |
| [SDK/Docs/终末地Shader2.5.md](../../SDK/Docs/终末地Shader2.5.md) | 终末地 | 2.5 早期入口与参数背景 |
| [SDK/Docs/终末地Shader2.6.md](../../SDK/Docs/终末地Shader2.6.md) | 终末地 | 2.6 半写实材质 |
| [SDK/Docs/终末地Shader2.7.md](../../SDK/Docs/终末地Shader2.7.md) | 终末地 | 2.7 环境与接触 |
| [SDK/Docs/终末地Shader2.8.md](../../SDK/Docs/终末地Shader2.8.md) | 终末地 | 2.8 皮肤光照 |
| [SDK/Docs/终末地Shader3.0.md](../../SDK/Docs/终末地Shader3.0.md) | 终末地 | 3.0 角色制作 |
| [SDK/Docs/终末地Shader3.1.md](../../SDK/Docs/终末地Shader3.1.md) | 终末地 | 3.1 面部、发梢和投影 |
| [SDK/Docs/终末地Shader4.0.md](../../SDK/Docs/终末地Shader4.0.md) | 终末地 | 4.0 精修与批量入口 |
| [SDK/Docs/终末地Shader4.1.md](../../SDK/Docs/终末地Shader4.1.md) | 终末地 | 4.1 刘海、眼部和发饰 |
| [SDK/Docs/终末地Shader4.2.md](../../SDK/Docs/终末地Shader4.2.md) | 终末地 | 4.2 升级、兼容和回退 |
| [SDK/Docs/终末地Shader4.3.md](../../SDK/Docs/终末地Shader4.3.md) | 终末地 | 4.3 发束、雨水与工坊输入 |
| [SDK/Docs/终末地Shader5.0.md](../../SDK/Docs/终末地Shader5.0.md) | 终末地 | 5.0 入口、逐槽检查和故障定位 |

## 独立角色、扩展和迁移交付

[案例图谱](../roles/案例.md)将制作线索与历史回读按 ID 关联。工程源、完整包、模型输入和已装内容要分开看。

| 原路径 | 类别 | 用途与容易出错的地方 |
|---|---|---|
| [RolePacks/README.md](../../RolePacks/README.md) | 入口 | 独立模块的边界和本机编译 |
| [SDK/Tools/RoleExtensions.txt](../../SDK/Tools/RoleExtensions.txt) | 清单 | 本地扩展登记 ID，区分有源码扩展与仅数据角色 |
| [DANIYA-RENDER-HANDOFF.md](../../DANIYA-RENDER-HANDOFF.md) | 单角 | 达妮娅材质研究、样张和后续任务。参数只在原角色上解释 |
| [RolePacks/Daniya/Brow/README.md](../../RolePacks/Daniya/Brow/README.md) | 单角 | 达妮娅 Brow11 局部修正，勿提升为公共脸影 |
| [RolePacks/Migration5/README.md](../../RolePacks/Migration5/README.md) | 重建 | 旧包迁移、宿主唯一性、多包同驻和回读材料 |
| [RolePacks/Migration5/Studio/README.md](../../RolePacks/Migration5/Studio/README.md) | 重建 | 恢复的 Unity 6 制作工程及输入限制 |
| [RolePacks/Migration5/Install.md](../../RolePacks/Migration5/Install.md) | 交付 | 20 角色历史批次的安装、路径、摘要与升级前提 |
| [RolePacks/Migration5/Gallery.html](../../RolePacks/Migration5/Gallery.html) | 模板 | 图鉴页面模板，实际图像和下载项由交付步骤提供 |

## 作者、原始声明与随包材料

按使用对象核原文。索引不授予素材使用权。原始声明、多处随包副本和第三方源均保留原路径。

| 原路径 | 类别 | 用途与容易出错的地方 |
|---|---|---|
| [AUTHORS.md](../../AUTHORS.md) | 署名 | 作者、贡献和署名约定 |
| [CITATION.cff](../../CITATION.cff) | 引用 | 机器可读引用信息 |
| [LICENSE](../../LICENSE) | 原文 | 框架仓库的许可文件 |
| [RolePacks/LICENSE.md](../../RolePacks/LICENSE.md) | 原文 | 角色扩展单独的使用条款，另核模型作者许可 |
| [THIRD_PARTY.md](../../THIRD_PARTY.md) | 来源 | 第三方组件与来源总览 |
| [SDK/CharacterBridge-Licenses/LICENSE.md](../../SDK/CharacterBridge-Licenses/LICENSE.md) | 随包 | SDK 许可入口 |
| [SDK/CharacterBridge-Licenses/THIRD_PARTY_NOTICES.md](../../SDK/CharacterBridge-Licenses/THIRD_PARTY_NOTICES.md) | 随包 | SDK 第三方声明 |
| [SDK/CharacterBridge-Licenses/SHA256SUMS.txt](../../SDK/CharacterBridge-Licenses/SHA256SUMS.txt) | 清单 | 随包许可文件校验 |
| [SDK/CharacterBridge-Licenses/Original/EndfieldRain/ASSET_LICENSE_BOUNDARY_CN.md](../../SDK/CharacterBridge-Licenses/Original/EndfieldRain/ASSET_LICENSE_BOUNDARY_CN.md) | 边界 | 雨水技术与原始素材使用边界 |
| [SDK/CharacterBridge-Licenses/Original/EndfieldRain/THIRD_PARTY_NOTICES.md](../../SDK/CharacterBridge-Licenses/Original/EndfieldRain/THIRD_PARTY_NOTICES.md) | 来源 | 雨水模块第三方说明 |
| [SDK/CharacterBridge-Licenses/Original/EZSoftBone-LICENSE.txt](../../SDK/CharacterBridge-Licenses/Original/EZSoftBone-LICENSE.txt) | 原文 | EZSoftBone 留存声明 |
| [SDK/Unity/Assets/Runtime/EZ/LICENSE.txt](../../SDK/Unity/Assets/Runtime/EZ/LICENSE.txt) | 随附 | EZSoftBone 随源或组件声明 |
| [SDK/CharacterBridge-Licenses/Original/Endfield-MIT.txt](../../SDK/CharacterBridge-Licenses/Original/Endfield-MIT.txt) | 原文 | Endfield 留存声明 |
| [SDK/Docs/Endfield-MIT.txt](../../SDK/Docs/Endfield-MIT.txt) | 随附 | Endfield 随源或组件声明 |
| [SDK/CharacterBridge-Licenses/Original/EndfieldRain-LICENSE.txt](../../SDK/CharacterBridge-Licenses/Original/EndfieldRain-LICENSE.txt) | 原文 | EndfieldRain 留存声明 |
| [SDK/Unity/Assets/EndfieldRain-LICENSE.txt](../../SDK/Unity/Assets/EndfieldRain-LICENSE.txt) | 随附 | EndfieldRain 随源或组件声明 |
| [SDK/CharacterBridge-Licenses/Original/JigglePhysics-LICENSE.md](../../SDK/CharacterBridge-Licenses/Original/JigglePhysics-LICENSE.md) | 原文 | JigglePhysics 留存声明 |
| [SDK/Unity/Packages/com.naelstrof.jigglephysics/LICENSE.md](../../SDK/Unity/Packages/com.naelstrof.jigglephysics/LICENSE.md) | 随附 | JigglePhysics 随源或组件声明 |
| [SDK/CharacterBridge-Licenses/Original/UMT-LICENSE.md](../../SDK/CharacterBridge-Licenses/Original/UMT-LICENSE.md) | 原文 | UMT 留存声明 |
| [SDK/Author/UMT/LICENSE.md](../../SDK/Author/UMT/LICENSE.md) | 随附 | UMT 随源或组件声明 |
| [SDK/CharacterBridge-Licenses/Original/UnityMMDTools-LICENSE.txt](../../SDK/CharacterBridge-Licenses/Original/UnityMMDTools-LICENSE.txt) | 原文 | UnityMMDTools 留存声明 |
| [SDK/Author/UnityMMDTools-LICENSE.txt](../../SDK/Author/UnityMMDTools-LICENSE.txt) | 随附 | UnityMMDTools 随源或组件声明 |
| [SDK/CharacterBridge-Licenses/Original/lilToon-LICENSE.txt](../../SDK/CharacterBridge-Licenses/Original/lilToon-LICENSE.txt) | 原文 | lilToon 留存声明 |
| [SDK/Unity/Assets/lilToon-LICENSE.txt](../../SDK/Unity/Assets/lilToon-LICENSE.txt) | 随附 | lilToon 随源或组件声明 |
