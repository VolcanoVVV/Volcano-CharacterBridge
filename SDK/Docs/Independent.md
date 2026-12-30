# SPT 5.0 共享服务端与角色语音

## 安装和注册

- 先核对框架、服务端、角色包及扩展版本。安装边界见[角色目录](../../RolePacks/README.md)。共享服务端位于 `SPT_Runtime/user/mods/CharacterBridge.Server`，各角色放在其 `Roles/<ID>` 中。
- 可选的 `LocalRole.<ID>.dll` 由本地 BepInEx 加载，只安装受信任的匹配版本。服务端分发的资源不负责安装客户端代码。
- 在仓库根设置 `CB_GAME` 与 `CB_UNITY` 后运行 `./Build.ps1`。角色独立制作，按[制作与注册](../../docs/roles/README.md)准备 `<ID>.zip` 和 `SHA256SUMS.txt`。5.0 隔离验证使用 [TestRegistration5.ps1](../Tools/TestRegistration5.ps1)。结构检查与真实语音播放分别记录。

## 角色语音数据

以下为 [4.1.6 原文](https://github.com/VolcanoVVV/Volcano-CharacterBridge/blob/4.1-legacy/SDK/Docs/Independent.md) 的格式示例。对照当前导出器和服务端的解析规则检查资源、ID 和数量限制。使用与当前版本匹配且允许分发的素材。

1. 在完成初次角色构建后，进入 ServerTemplates/<角色ID>/Volcano-<角色ID>/。创建 UTF-8 编码的 Voices.json。下例仅供演示，请换成自己稳定、唯一的 24 位小写十六进制 ID。禁止与已有角色记录、其他声音或游戏 ID 冲突。
2. 提供匹配当前 EFT 的 Unity Voice 资源包和 TagBank 数据。内部名采用 cbv_角色小写名_变体，示例为 cbv_appraiser_jp。将可由游戏加载的 Voice 主资源放在 bundles/voices/cbv_appraiser_jp_voice.bundle。若音频独立打包，另放 bundles/voices/cbv_appraiser_jp_audio.bundle，主包需按该依赖构建。单包形式可将 separateAudio 设为 false 并省略音频分包。裸 WAV、MP3 或重命名文件无法替代 Voice 资源。
3. 按制作手册重新构建 Appraiser 并回读。导出器按清单生成资源键和依赖。无需手动修改模板中的 bundles.json。检查 Build/Appraiser-Server.zip，再将角色目录安装到同版本框架，重启服务端与客户端。
4. 一包可含 1 到 16 个语音变体。key 以小写字母开头，限小写字母与数字，共 1 到 20 位。label 是工坊显示名，最长 48 字符。换语言可新增一条记录，请为每个变体独立分配 ID 与资源。角色没有附加声音时省略 Voices.json 和相关资源。

```json
{
  "version": 1,
  "voices": [
    {
      "id": "a43f0f3721fc8031799b23da",
      "key": "jp",
      "label": "鉴定师 · 日语",
      "separateAudio": true
    }
  ]
}
```
