# CharacterBridge 5.0 角色与 Shader 工程

使用 Unity 6000.5.7f1，目标平台为 Windows x64、D3D11。请解压到短路径，用 Unity Hub 打开 `SDK/Unity`。初次打开会导入模型和纹理。保留 SDK、RolePacks 的相对路径，以及所有 .meta 文件。

## 角色资源

- 在 Project 窗口选择 `Assets/Port/<角色 ID>/avatar/Avatar.prefab`。同目录有实际绑定的网格、材质、贴图、表情与角色配置。其余四个子目录分别是上衣、下装、头部和第一人称手臂的宿主。宿主在运行时按路径绑定 EFT 骨骼。
- `Assets/Port/Roles.json` 记录每个角色实际使用的资源地址和 Shader 文件。Toon 用于场景，Portrait 用于肖像。通用样式生成物在 `Assets/CBGenerated/Roles`，绝区零角色在 `Assets/CBGenerated/Zenless40`，独立着色器在 `Assets/Recipes/<角色 ID>/Private`。检查共用的 include 文件时也要保留 SDK 中的 `Unity/ShaderSources`。
- 这是从已有成品恢复的可编辑 Unity 工程，包含成品分辨率的贴图与网格，原始 PMX、美术源文件与作者工程仍应单独保存。编辑时保留绑定姿势、骨骼顺序、纹理色彩空间和着色器名称。请避免重新导入通用角色配方时覆盖专用材质。
- `SDK/PortTemplates` 含各角色的数据和随附说明，并保留佩丽卡的专属 Unity 6 动作包。通用舞蹈和游戏程序集不在工程中。扩展源码在同级的 `RolePacks`，编译扩展时另需本地 5.0 依赖。

## 校验和构建

1. 从菜单选择 **CharacterBridge → 5.0 角色 → 检查全部角色**。若存在缺图、骨骼或着色器错误，先解决 Console 中第一条报错。
2. 在 `Assets/Port` 下选中角色目录或其中一个资产，使用 **构建选中角色**。也可选 **构建全部角色**。此入口直接构建现有角色资源，不要求安装 4.1 或运行游戏。
3. 查看 Console 中的 `PORT PROJECT OUTPUT`。每次在 `SDK/Build/Ported-随机编号/Roles/<角色 ID>` 新建独立输出。Bundles 子目录保存 Unity 编译收据。构建不会自动覆盖游戏。更新前请先备份旧角色目录，成品另需配套客户端、服务器和角色扩展。
4. 构建会用完整原比例模型拍摄三张 512 × 512 的透明 PNG。把同一输出目录里的 `Portraits/volcano_<小写ID>` 连同 `cards.txt` 放入游戏的 `BepInEx/plugins/CharacterBridge/Portraits` 下。保留每个角色自己的子目录。手动更换模型后请一并重建图片，旧清单与新模型的 CRC 不匹配时会回退到游戏预览。
5. `Source.sha256` 校验交付时的全部文件，`SDK/SHA256SUMS.txt` 只校验原 SDK。Unity 导入后会产生 Library 等本地缓存，不需打包。

构建时请保留四个宿主独立的内部包名。SPT 引用路径仍为 `volcano_<小写ID>/head.bundle` 等。构建后会让所有选中角色的宿主同时驻留，验证 Unity 内部文件和预制体地址互不冲突。

## 角色扩展与配方

工程保留 SDK 生成着色器时用到的材质描述与性能配置、角色独立着色器通道、物理参数和 8 个扩展项目。模型构建无需运行扩展。要从源码重新编译扩展，在安装了 .NET 10 SDK 和 PowerShell 7 的机器上，将 `CB_GAME` 指向已有 IL2CPP interop 程序集的 5.0 根目录，并将 `CB_UNITY` 指向对应的 Unity.exe。在解压目录运行以下命令。

```powershell
$test = & ./SDK/Tools/TestUnity6.ps1 -Editor $env:CB_UNITY -VerifyInputs -PassThru -BuildBundles -WithDance
& ./SDK/Tools/BuildRoleExtensions.ps1 -GameDir $env:CB_GAME -ClientResources "$test/Build/ClientResources"
```

角色扩展输出在 `RolePacks/<ID>/bin/Release/net10.0`。请使用与角色匹配的 DLL。达妮娅的 Physics.json 是扩展内嵌资源。眉部修正和两个深度通道已进入当前 Shader，Brow 子目录的说明为历史记录，涉及原始工程的试验不需要重跑。菜单直接使用项目内的 Shader 文件，不会自动重新生成材质或覆盖已经调整的专属通道。

游戏内安装请用单独提供的角色包。所有内容仅供本机迁移和验证。代码许可、角色附带说明及第三方资源的使用条款分别适用。
