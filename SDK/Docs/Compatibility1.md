# 兼容性与升级

[5.0 兼容性与扩展边界](../../docs/architecture/界限.md) · [核对实际依赖](../../docs/architecture/耦合审计.md) · [4.1-legacy 原文](https://github.com/VolcanoVVV/Volcano-CharacterBridge/blob/4.1-legacy/SDK/Docs/Compatibility1.md)

5.0 运行于 IL2CPP，旧 Mono 客户端、角色扩展和旧版 Fika 适配均不能直接复用。先保存可回退的原安装、档案和制作输入，再在独立 5.0 环境测试。SDK、角色数据、可选 DLL 与动作包分别核对版本和校验值。角色 ID、语音、商人记录和档案引用需保持一致。

- 接入扩展前先读[角色扩展](../../RolePacks/README.md)。核对项目直接引用、实际加载的程序集版本、公共接口和卸载后的恢复。
- 发布前按[验收手册](../../docs/qa/README.md)分别检查无扩展、单角色、多个包同驻和移除后的回退。实际部署需单独授权。
- 旧包修复请使用上方原文对应的 4.1 检出。版本锁、原始配方和输出摘要要成组保存。
