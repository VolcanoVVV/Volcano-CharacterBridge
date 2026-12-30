# 5.0 表情状态调查与待机接口

Signals23 将状态从 9 项扩展到 25 项。前两档的 16 项已接入客户端，默认不绑定，不修改已有表情库。下表记录最初的调查和验证依据。文件键及实际判定见[表情工坊](ExpressionWorkshop.md)。

原有九项是瞄准、开火、冲刺、受击、流血、震撼、低血量、力竭、死亡。旧事件名及版本 1 存档格式保持不变。以下候选来自本地 5.0debug 的 BepInEx/interop/Assembly-CSharp.dll，已核对成员名称，尚未在战局验证触发时序及不同角色的可用性。

## 推荐顺序

| 顺序 | 状态与表情建议 | 可用信号 | 需要验证 |
| --- | --- | --- | --- |
| 1 | 屏息，收紧眼睑和嘴角 | PhysicalBase.HoldingBreath | 与瞄准叠加。松键、体力耗尽、放下枪时释放 |
| 1 | 换弹，垂眼或抿嘴 | Player.FirearmController.IsInReloadOperation() | 普通换弹、快速换弹、逐发装填、中断和切枪 |
| 1 | 故障，皱眉或惊讶 | FirearmController.Malfunction | 区分发生故障和排障中。开火时只在上升沿触发惊讶，排障或切枪后释放 |
| 1 | 喘息，张嘴和疲态 | Player.HeavyBreath、PhysicalBase.BreathIsAudible | 验证停跑后仍保留的时长。与力竭分开，台词期间优先让语音驱动嘴型 |
| 2 | 疼痛、骨折、重出血 | IPain、IFracture、IHeavyBleeding、ILightBleeding | 查活动效果及对应 Suppressed 接口。止痛、止血和夹板分别测试。已有流血规则作后备 |
| 2 | 脱水、饥饿、震颤、中毒 | IDehydration、IExhaustion、ITremor、IIntoxication、ITunnelVision | 交叉检查 Hydration、Energy，避免把能量耗尽当成冲刺力竭。阈值设进出滞回 |
| 2 | 趴下、侧身、架枪 | Player.IsInPronePose、MovementContext.Tilt、IsInMountedState、FirearmController.BipodState | 对倾斜设置死区。区分展开脚架、脚架操作和已架稳 |
| 3 | 治疗、投掷、近战 | MedsController、GrenadeHandsController、QuickGrenadeThrowHandsController、KnifeController | 控制器只能初筛。确认实际使用、松手或挥击事件后再接入 |
| 3 | 落地、翻越 | MovementContext.IsGrounded、Player.Velocity、IsVaultingPressed | 需要速度与状态转换组合判定。按键意图和台阶颠簸都可能误报 |

战局先测试屏息、换弹、故障和喘息。复用 PlayerEyes 中已取得的玩家与手持控制器，按已绑定规则采样。动作跟随每帧输入，健康效果沿用低频采样。切换玩家和武器时清理旧状态，预览不采样。检查 IL2CPP 真机日志、重复切枪、受击打断和长时间分配，第三档仍为候选。

## 待机接口

客户端内部每个 ExpressionMixer 实现 IIdleExpression。调用者在主线程按已保存预设 ID 调用 TryPlayIdle(presetId, fadeInMs, holdMs, fadeOutMs)，默认 180、600、250 毫秒，单项范围 0 至 3000。返回 true 表示接受一次播放请求。CancelIdle() 立即撤销，下一次混合回到基础表情或状态层。关闭自动触发、未知或空预设、已有待机和尚未释放的规则都会拒绝请求。

混合器遇到预览、瞄准、开火、冲刺、受击或采样到的健康状态会让待机退出，重置及重新编译时也会清除请求。此接口不导出给第三方，不写入第十条规则，不自动抽取或播放。

未来由调度器判断低速持续时间和冷却，排除背包、说话、使用物品及交互。开始移动时调用 CancelIdle()。哈欠可分为眯眼、张嘴、恢复三个阶段，还需处理语音抢占。每个角色单独记录冷却与上次抽取结果，避免多人同步。
