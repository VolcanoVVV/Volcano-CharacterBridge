---
name: characterbridge-shader-author
description: 为 CharacterBridge 5.0 实现或审查一款游戏的独立画风、Toon 与 Portrait 材质、脸影和环境输入。适用于排查画风串扰、专属 Shader 与公共渲染契约的边界。
---

# 从一个材质槽贯穿到实际绘制

在含 SDK/Unity/ShaderSources 的 5.0 源码中定位目标。先读 docs/shaders/AI.md 与本地约定。SDK/Docs/Render33.md 只在部分开发副本存在。可在全新目录按 docs/shaders/README.md 跑 PaperDemo 隔离实验。仅有成品时先识别包内渲染器、版本和真实使用的材质。请求新游戏风格时，确认授权参考、目标材质、视图与可接受的回退。

1. 固定模型、姿态、机位及灯光，区分角色输入错误、画风算法和相机/公共光照错误。核对实际绑定与编译清单，游戏名不能证明走了哪一路。
2. 单模型 UV、贴图、脸朝向、色阶或个别槽差异留在配方。可复用的游戏算法独立存放在 ShaderSources/Games，跟踪 Editor 中 CBStyleProfile、CBGameShader、CBShaderIsolation 与编译器。以当前实际存在的独立模块为对照。不要把整个游戏的分支塞进 Shared、Host1 或 IL2CPP 客户端。
3. 先复用现有 Render API 与宿主输入。新增公共能力时记录单位、空间、缺省、旧包读写与隔离测试。避免全局关键字泄漏。修改源文件并验证生成路径，不能只改导出的临时 Shader。
4. 分别回读 Toon 和 Portrait、依赖与材质槽。锁姿态扫光和锁光换表情，检查脸影左右轴、线性遮罩、透明、遮挡、发丝和描边。分别测无灯与缺输入，验证干湿往返和相机切换。对照另一画风、无扩展与旧版数据，卸下模块后应恢复原有渲染。
5. 报告回读证据、首个失败点和未测视图。即使编辑器预览正常，也要单列相机提交与游戏实拍。
