# Unity 6 SDK 速用指南

[起步页](../开始制作.html) · [制作手册](../../docs/roles/README.md) · [选配确认](../../docs/roles/AI.md) · [验收](../../docs/qa/README.md)

| 当前输入 | 入口 | 应保留的证据 |
|---|---|---|
| 还没有角色 | [试件](../../docs/examples/Invoke-Probe.ps1) | 新建目录、转换记录、构建与回读 |
| PMX 或已导出交换文件的自制模型 | [起步页](../开始制作.html) | 独立 SDK、扫描结果、映射、原素材清单 |
| 已转换到 Unity 输入 | [骨架与材质](../Guide.md) | 配方、分件、私有依赖、`Starter.Build` 与 `Starter.Validate` 分开的日志 |
| 已有受信任角色工作区 | [回读工具](../Tools/New-Unity6RoleCheck.ps1) | 已核实的 RoleRoot、构建选项及新输出目录 |
| 已有成品角色 ZIP | [注册与语音](Independent.md) | `TestRoleZip.ps1` 和 `TestRegistration5.ps1` 的独立结果 |

Unity 使用 6000.5.7f1。每次只让一个编辑器实例占用制作副本。模型、贴图或映射变动先核对源，单独改配方时保存并退出编辑器，再构建并独立回读。主线禁止旧的一键制作子命令。历史环境与指令见 [4.1.6 原文](https://github.com/VolcanoVVV/Volcano-CharacterBridge/blob/4.1-legacy/SDK/Docs/UnitySDK速用指南.md)。
