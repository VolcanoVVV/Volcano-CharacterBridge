# CharacterBridge 5.0 开发手册

[耦合审计](architecture/耦合审计.md) · [打开离线书](index.html) · [给 AI 的入口](AI.md) · [原始资料索引](reference/README.md) · [项目首页](../README.md)

适用 SPT 5.0.x IL2CPP、Unity 6000.5.7f1、CharacterBridge 0.9.0 开发线。先确定正在维护的检出与实际使用的包。下表的两列分别讲清操作原理与执行要求。Markdown 是维护源，离线书由这些页面生成。

## 我现在要做什么

| 任务 | 开发者与作者 | AI 执行书 |
|---|---|---|
| 判断该改客户端、SDK、公共渲染、画风、角色还是服务端 | [模块界限与增删规则](architecture/界限.md) · [变更卡](architecture/变更卡.md) | [评审与改动路由](architecture/AI.md) |
| 给一个角色写可卸载的 DLL | [角色扩展示例](examples/Probe01/Entry.cs) · [离线验证脚本](examples/Invoke-ExtensionProbe.ps1) | [扩展注册和检查](architecture/AI.md) |
| 从 PMX 或自制模型开始，直至 ZIP 和隔离注册 | [完整制作手册](roles/README.md) · [制作卡](roles/制作卡.md) | [开工先问选配](roles/AI.md) |
| 看真实模型如何处理手部、材质与表演 | [20 个角色与历史分支](roles/案例.md) | [按素材判断可选能力](roles/AI.md) |
| 为一款游戏写画风，或修一个人的渲染 | [画风隔离和纸绘实验](shaders/README.md) | [Shader 开发与审查](shaders/AI.md) |
| 修工坊、首帧、武器、注视、舞蹈、镜头、换装 | [客户端与服务端排障](runtime/README.md) | [运行时定位顺序](runtime/AI.md) |
| 验证一次改动，检查交付与回退 | [验收、安装前检查和回退](qa/README.md) | [按证据分层交接](qa/AI.md) |
| 找旧教程、来源和当年的经验 | [主题目录](reference/README.md) · [外层工作区](reference/工作区.md) | [冲突资料怎么判断](reference/AI.md) |

## 第一次接手，先走哪条路

**作者**　先确定拿到的是原件、可编辑工程还是玩家包。没有可分享模型也能用[几何试件](examples/Invoke-Probe.ps1)验证制作工具。确认需求后再进正式工程。别拿现成角色的映射覆盖另一个人的手指、表情和材质。

**程序开发者**　先画出一次数据从哪里来、在哪使用、何时恢复。用一个有扩展角色与一个无扩展角色做对照。修改前填[变更卡](architecture/变更卡.md)，找出能单独撤回的最小改动。修改后可用[边界检查](tools/review_boundaries.py)查单角特判和跨画风引用。脚本示例默认从 **5.0 Git 根目录**执行，另有标明的外层迁移命令除外。

**画风作者**　先看表面输入与 Toon、Portrait 的差别。再用不含角色素材的 [PaperDemo](examples/PaperDemo.cginc) 实验检验独立画风能否加入。模板、游戏规则和单个角色的参数分别维护。

**测试与发布人员**　先核实拿到的组件。核心、共享服务端、独立角色、缩略图、可选插件和动作有不同的安装路径与生命周期。按[验收表](qa/README.md)记录证据。只读资料不要求启动游戏或打开档案。

## 在本机用书

打开本目录的 `index.html` 即可阅读和搜索，断网可用。使用「开发者」和「AI 执行」切换读者，侧栏搜索可跨章节找文件名或关键词。章节之间可以复制地址栏中的定位链接。打印时保留当前章节。书中嵌入本套手册，原文件、示例、源码和专题历史原文仍用相对链接，需保留仓库目录。Git 平台不能直接运行离线书时，按上表读 Markdown 即可。

## 使用随库技能

[技能源目录](skills/)内保留四个可移植的工作流。每个工作流只需读对应的 SKILL.md，也可以安装给本机 Codex。未使用 Codex 时直接把 [AI 总执行书](AI.md)交给协作者。技能无法替代原模型、Unity、插件、外部依赖和实际测试。

| 技能 | 一条可以直接使用的任务 |
|---|---|
| [characterbridge-maintainer](skills/characterbridge-maintainer/SKILL.md) | `$characterbridge-maintainer 检查加载页检视时手和枪不同步，先只读定位责任层，给出一组反例。` |
| [characterbridge-role-author](skills/characterbridge-role-author/SKILL.md) | `$characterbridge-role-author 先只读审查我的 PMX，列出缺失的眼部和物理输入，问我选配再开工。` |
| [characterbridge-shader-author](skills/characterbridge-shader-author/SKILL.md) | `$characterbridge-shader-author 为一个新画风设计头发高光，给出独立目录、输入和不影响其它游戏的检查。` |
| [characterbridge-release-audit](skills/characterbridge-release-audit/SKILL.md) | `$characterbridge-release-audit 比对本次 SDK、角色包和客户端的可交付范围，只读核对，不安装。` |

```powershell
# 默认仅检查，Match 表示两个随库文件对应的内容一致
pwsh -NoProfile -File ./docs/tools/Install-Skills.ps1
# 仅在要安装给本机 Codex 时执行。指定 -Destination 可选择独立的 skills 目录
pwsh -NoProfile -File ./docs/tools/Install-Skills.ps1 -Install
```

[安装工具](tools/Install-Skills.ps1)默认使用 `CODEX_HOME/skills`，未设置时使用用户目录的 `.codex/skills`。先检查四份，遇同名但不同内容或文件不完整会停止。保留本机定制并另存备份，比较差异后再决定如何合并。新会话中核对技能列表。若尚未自动识别，可直接引用本页链接。卸下时先核对目标文件夹归属与本地修改，再将相应技能文件夹移出技能搜索目录，项目源码不依赖它们。

文档维护见[归档规则](reference/AI.md)，历史数值复核见[验收手册](qa/README.md)。
