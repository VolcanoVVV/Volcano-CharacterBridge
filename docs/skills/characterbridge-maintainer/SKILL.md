---
name: characterbridge-maintainer
description: 定位 Volcano-CharacterBridge 5.0 的功能开发、故障排查或代码评审入口。用于区分客户端、独立扩展、服务端、SDK、角色数据及画风的责任与回归范围。
---

# 先找产生差异的边界

以用户指定的检出为准。外层 SPT-Character 中主线通常是 Volcano-CharacterBridge，核实 SDK/Client/IL2CPP、SDK/VERSION、Git 根和改动。遵守生效的 AGENTS.md。若有 docs/architecture/AI.md，按其中的任务路由取证。只有安装包时先留存组件版本、清单和日志，别把旧工程当正在运行的源码。

- 先划分角色、视图、时间点、是否装扩展四个变量。对照同个角色不同相机、同相机不同角色、首次可见与切换后、加载和释放。把已观测、推断和下一步区分开。
- 查 SDK/Client/CharacterBridge.csproj 实际编译项。先跟踪 BridgePlugin → ClientSession → 对应回调。菜单看 OverviewRuntime/PreviewStage，首帧与异步看 RoleReadiness，战局看 PlayerRoster，工坊看输入、配置、消费点及复原。IL2CPP 代理有方法并不保证原生补丁命中。记录真实回调和相机，防内联或共享实现。
- 注册和资源路由归 SDK/SharedServer。个体骨骼、材质、参数、动作和校准归配方、作者导出器或 RolePacks 下对应本地插件。游戏画风归 SDK/Unity/ShaderSources/Games。只有独立样例也能复现的公共缺陷才改公共实现。不要给客户端、共享 Shader 或服务端加入角色名、槽号或特定骨索引分支。
- 对跨层改动先写出生产者、消费点、缺省、未安装路径和卸载恢复。用 docs/tools/review_boundaries.py 只读筛选新增引用，再人工检查实际编译和消费处。需要单角扩展时参考 docs/examples/Probe01。服务端角色数据不得指定代码入口。第三方适配和可选 Dance 应能单独移除。
- 按请求范围给出定位或实施修复。用原复现、无扩展角色、另一画风及切换卸载复核。报告实际运行的检查、版本和未覆盖场景。仅调查时不改文件，不把构建自动扩大成安装、进战局或推送。
