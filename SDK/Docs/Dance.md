# 单机动作附属插件 · 0.9.0 开发验证版

适用于 SPT 5.0.0 正式版与 Unity 6000.5.7f1。当前只验证单机路径，Fika 和 DanceFika 等待后续适配。请勿混装 4.1 的 DLL 或 Unity 2022 资源。

## 5.0 安装和使用

1. 从仓库根执行 `./Build.ps1 -GameDir $game -Editor $editor -WithDance`。Core 和 Dance 各自生成 ZIP。对于导出时去掉水平移动的旧动作，追加 `-TravelDirectory $travel`，其中 `$travel` 指向本地持有的 CBX 文件目录。目录中的 `.xz` 文件经格式、范围、闭环及哈希检查后打入 Dance ZIP 的 `BepInEx/plugins/CharacterBridge/Dance/Travel`。已有匹配的八份 Unity 6 资源时可用 `-SkipUnity`。
2. 关闭测试客户端，将同版 Core 和 Dance 按 ZIP 内部结构安装。客户端附属目录为 `BepInEx/plugins/CharacterBridge/Dance`。Core 单独安装时不占用 N 键。
3. 角色和动作包分别由服务端注册。动作键使用 `characterbridge/actions/*.bundle`，资源放在 `SPT_Runtime/user/mods` 下对应模组中。Dance ZIP 不含动作、模型或音频。更新动作包前关闭服务端和客户端，重新启动后核对校验与加载日志。
4. 日志依次检查 `Dance add-on ready`、`Action library ready` 与 `Wheel catalog`。`travel=N` 表示该动作包恢复了 N 条位移。只匹配原始单轨字节的 SHA256，已有横向移动的动作不会叠加。没有兼容动作时不能打开转盘。专属待机不会出现在其他角色的动作列表。
5. 长按 N 打开，滚轮换页，R 编辑，再次选择正在播放的动作停止。左 Ctrl + F11 设置镜头、注视、装备隐藏、表情策略、缩略图、悬停预览和音量。音频距离只影响带有距离信息的其他舞者，本人独舞保持设定音量。
6. 轮盘按账号存储在 `BepInEx/config/CharacterBridge/accounts/aid-<账号>/wheel.json`。切换或回退之前请备份配置。卸载附属插件时关闭客户端并将整个附属目录移出插件目录。

合并实机验收见 [VERIFY.md](../../VERIFY.md)。以下保留旧环境说明供回退参考。

4.1.6 的 Fika、跟跳和旧动作包回归见 [4.1.6 原文](https://github.com/VolcanoVVV/Volcano-CharacterBridge/blob/4.1-legacy/SDK/Docs/Dance.md)。
