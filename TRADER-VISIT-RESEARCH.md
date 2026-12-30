# 5.0 商人访问模型 · 宿主调查

目标客户端为 1.3.5.48982、Unity 6000.5.7f1、BepInEx IL2CPP。原始调查阶段只做观察。Hosts14 已在[模型工坊](SDK/Docs/ModelWorkshop.md)中增加可关闭的商人外观替换，覆盖对话屏幕、独立对话窗口及剧情演员识别。下文保留原始调查和待实测项。

## 已核对的入口

| 来源 | 已确认信息 | 在 CharacterBridge 的用途 |
|---|---|---|
| SPT-GalgameDialogue 的 Integration/DialogueHooks.cs | TraderDialogScreen.Show(TraderDialogScreenController) 和 Close() 是一对访问边界。还存在仅打开 TraderDialogWindow、旁白、NPCObject.PlayAction 的路径 | 先锁定一对有明确退出边界的屏幕方法。窗口或剧情没有进入这条路径时需分别验证 |
| 同项目 Portraits/NativeTraderActor.cs 和 SceneActor.cs | ITraderAnimationController.Animator 的返回值是 EFT.NPCObject。NPCObject._reader._animator 才是序列驱动的动画器。注册表按 ETraderType 索引，可能有对象而没有当前可见骨架 | 优先看当前控制器，其次按精确 TraderId 转换和注册表查找。记录来源，不能只凭注册表命中决定隐藏对象 |
| SPT-DeepseekFollower 的 Client/TeammateAppearance.cs | 展示实例与宿主分离，保留原骨架和控制器，单独处理武器与装备、传送重置、尸体及回收 | 后续用独立宿主适配器复用现有双骨架。普通 AI 的 PlayerBody 流程与商人剧情对象分开。不要移植碰撞体调整、队友协议或全局遮蔽 |
| 本机 BepInEx/interop/Assembly-CSharp.dll | 已用 Mono.Cecil 核对 Show、Close、TraderId、RaidInteractiveDialog、AnimationController、NPCObject._npcs 和 _reader。客户端离线检查涵盖新增两个 ModulePatch 的目标、参数类型及生命周期归属 | 能解析目标尚不能证明某个商人或场景会触发。待实机确认 |

## 观察器用法

1. 在角色工坊的通用设置 → 系统 → 诊断中展开进阶选项，开启「商人访问采样」。默认关，开启后才安装两个观察补丁。
2. 从已有商人列表进入访问界面，等至少 4 秒，播放一句对话或切换一个选项，返回。再进同一个商人，换另一个商人，分别退出。可以对照一次普通交易界面。完成后关闭采样。
3. 在 BepInEx/LogOutput.log 搜索 `CB trader`。记录 ready、visit begin、样本变更、sample complete 和 end。每次 Show 最多取 8 次，间隔至少 400 ms，状态重复不刷屏。只检查目标层级和动画器相邻的一层。没有场景全局搜索、拍照、上传、档案或台词记录。
4. 如只看到 ready，说明这次访问没有被当前入口捕获，需复查实际窗口、旁白或补丁。不能据此判断商人没有模型。source=narration 来自同身份剧情演员。source=none 表示窗口内未找到可关联对象。assigned 来自对话控制器，registry 来自枚举映射。raidDialog 只是控制器标记。

| 字段 | 解释 |
|---|---|
| npc / animator | 商人枚举与序列动画器是否存在 |
| skins / enabled | NPC 根下有网格的蒙皮组件总数及处于启用状态的数量。启用不能证明已被镜头绘制 |
| bound | 根骨骼处于所选动画器层级内的蒙皮数量 |
| outside | 位于 NPC 根外、根骨骼仍属于所选动画器的相邻蒙皮数量。须继续验证所有权，避免隐藏道具、同场角色或布景 |

## 原始准入条件及实机复核项

- 至少两位商人各重复访问两次，确认 show/close 成对、实际类型、对话中途换人、延迟加载、镜头切换和退出销毁。若有多个候选，仅在名称、绑定关系和实际镜头证据一致时继续。没有 3D 宿主的平面头像另行立项。
- 在隔离版本里先叠加佩丽卡的透明调试骨架，对照头、颈、肩、肘、腕、眼睛和坐姿。不能假设剧情骨架与玩家 52 关节等价。保留源演员执行动画、配音、交互和剧情。
- 仅在新展示实例验证成功后按渲染器逐项接管。保存进入前状态，恢复时只归还本实例写入且仍拥有的状态。关闭、失败、换场、切换和卸载均需回归。
- 冷加载、二次打开、播放台词和退出分别检查峰值帧耗、常驻内存及释放。没有活动访问时不得逐帧扫描模型。
