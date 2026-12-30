# 达妮娅眉下阴影修正 · Brow11

从 Volcano-CharacterBridge 根目录用 PowerShell 7 构建。此入口复用 Render10 的压缩索引、手部静止姿态及舞蹈通道，保留原工程。直接对原始角色目录运行通用构建工具会重新引入旧灰片。

```powershell
$role = & ./RolePacks/Daniya/Build-Brow.ps1 -Editor $env:CB_UNITY
Get-Content "$role/role-bundles.sha256"
```

仅发布 `ServerStage/SPT_Runtime/user/mods/Volcano-Daniya/bundles/characterbridge/daniya.bundle` 到合并服务端的 `Roles/Daniya/bundles/characterbridge/`。保留安装目录现有四件装备、客户端和动作。源码输入指纹在构建脚本中，指纹变化时要重新检查 UV、槽名、三角形数量和插入位置。

## 定位与修复

在相同灯光和相机下关掉自阴影仍能重现。单独停绘 M010_zhou1 消除两块眉下灰片，停绘 M008_jie1 还会同时丢失睫毛。只在压缩前去掉前者的 72 个三角形和后者 4 片独立眼褶的 42 个三角形。保留空槽与全局顶点编号。后续槽的局部基址由 SDK 的 CompactIndices 处理，CBOutlineTests 覆盖中间空槽。

Socket.cginc 在角色私有 WaveFace 的面部皮肤上计算柔和暖色明暗。使用头部坐标下的光向、视向和距离衰减，避开眼白和后脑。未修改透明裁切、混合、深度写入或合成通道。

## 2026-12-26 复验

- Unity 6000.5.7f1 的 Starter.Validate、GripCheck.Staged、CBOutlineTests 通过。78,285 顶点、100,326 三角形、29 槽、642 骨骼，UInt16 索引占 601,956 字节。
- 对照 Render10 的 232 条记录一致，包括顶点与法线、另 27 槽的索引与包围盒和全部 204 个形态的名称、权重及顶点、法线、切线增量。单眼闭合 100、张嘴 76 组合另作同帧截图。
- TestUnity6Interactions 使用实装四件装备和佩丽卡作对照，启用 VerifyInputs、ManagedCloth、WithRoles、WithDance 和 CB_ACTOR_BENCH=1。通过 30/60/120 Hz 说话与预览、四分辨率双角色合成、近景自阴影及八方向舞蹈深度遮挡。八方向均为 changed=0、leaks=0。Unity 离线结果不代表游戏帧率或实机验收。
- 本机记录在 SDK/Build/DaniyaBrow11。verified.log 指向完整回归工程，Check 下保留两个包的逐形态校验和截图。Delivery/Switch-Brow11.ps1 默认只校验，-Mode Rollback 恢复旧模型，-Mode Install 恢复新版。切换前退出游戏。

| 角色包 | SHA-256 |
|---|---|
| Render10 | `FAC7AF883A5C595C0A50089784404FB7C72C3CDC06C4AC06C8720BF7587E85BB` |
| Brow11 | `5A281C513DE8C834F00ACD01275D5325ED5C7631DF9F2DCD517152666D742F5E` |
