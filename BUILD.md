# 从源码构建拂晓 0.3.0

## 快速构建主插件

在 Windows x64 上准备 PowerShell 7.2 或更新版本、.NET 11 SDK，以及已装 BepInEx 5 和 Configuration Manager 的《核选项》0.35。测试用 SDK 为 `11.0.100-rc.1.26425.128`。脚本使用游戏的 Managed 程序集和 BepInEx 自带的 Mono.Cecil，不会修改游戏目录。

1. 从 **0.3.0 早期测试版**轻量包、升级包或完整包中取出 `BepInEx/plugins/DawnVisualPack/DawnVisualPack.dll`，放在源码根目录的 `inputs/DawnVisualPack.dll`。原始 DLL 的 SHA-256 应为 `9689A5AC4E8E12DC4DC9E667A327324FC83AD6736452FF19AC39A156047ED9E4`。
2. 确认游戏中有 `BepInEx/plugins/ConfigurationManager/ConfigurationManager.dll`。
3. 在源码根目录打开 PowerShell，运行以下命令。提示时输入含有 NuclearOption.exe 的实际目录。

```powershell
$game = Read-Host '游戏根目录'
.\build.ps1 -GameRoot $game
```

脚本用 Mono.Cecil 读取已发布的天气核心与机库组件，重新编译 Unity 6 适配器、主插件和预加载器，并进行依赖检查和 F1 离线测试。保留原始输入文件，编译结果不能直接当作下一轮的原始输入。

| 路径 | 内容 |
| --- | --- |
| `build/dawn-share/stage/BepInEx/plugins/DawnVisualPack/` | 新主插件，可单独用于轻量版 |
| `build/dawn-share/stage/BepInEx/patchers/` | 配套预加载器，使用已有完整渲染扩展时与主插件一起更新 |
| `reports/player-share/f1-config-probe.txt` | 检测结果，结尾应有 `failures=0` |

源码中的构建脚本默认将 Unity 渲染图记录的调用文件路径映射到 `/_/DawnVisualPack`，避免写入开发者本地目录。若需对照已有构建，可用 `-SourceRoot` 指定该次构建记录的源码根目录。不同的路径、编译器或依赖可能产生不同的 DLL 哈希。输入校验针对原始发行包中的文件。

## 修改核心、机库和着色器

- `src/` 包含插件入口、F1、多语言、天气、云层、大气、海面、飞行特效和渲染桥接。
- `unity6/` 包含 Unity 6 适配器与海面顶点着色器。快速构建复用已编译的海面着色器。
- `rules/` 和 `tools/` 包含上游组件的保留清单、修改规则和裁剪工具。
- `tests/` 包含离线测试。它们不会启动游戏，实际帧率、画面与兼容性仍需实飞确认。

若需重新编译 `OceanFFT.hlsl`，可使用旧版 0.7.3 分享包中的 `BoscaliSummerVisualPack.dll`，同时准备 UI Plus 0.3.1 原始 ZIP。此路径会更新旧核心、编译海面着色器并重新裁剪机库。

```powershell
.\build.ps1 -GameRoot $game -Baseline .\inputs\BoscaliSummerVisualPack.dll -UiPlusZip .\inputs\UIPlus.zip
```

脚本还保留从 Boscali Summer 0.2.17.1 原始 DLL 裁剪的入口，此次没有该版本的原始 DLL 可供验证。各种输入都有固定哈希检查。不要用其他版本替换输入或直接删除检查。

## 可选的 DX12 插件与完整包

在装有 MSVC x64 和 Windows SDK 的 x64 开发者 PowerShell 中确认 `cl.exe`、`dumpbin.exe` 和 `fxc.exe` 可用。首次执行会下载并核对三个 Unity 原生接口头文件，也可预先放在 `build/cloudmotion/Unity/`。

```powershell
.\neural\Build-CloudMotion.ps1 -DeveloperShell -Check
```

脚本生成 `build/cloudmotion/DawnCloudMotion.dll` 并运行 WARP 离线测试。维护者使用的本地工具布局另支持 `-ToolsRoot`，包含 MSVC 14.44.35207 与 Windows SDK 10.0.26100.0。

如需重新打包，将已有完整包解压到 `inputs/runtime/`，保留其目录结构。先完成主插件与 DX12 插件的构建，再运行以下命令。请使用 64 位 7-Zip。省略 `-SevenZip` 可改用 ZIP。

```powershell
$sevenZip = (Get-Command 7z.exe).Source
.\neural\Package-Share.ps1 -RuntimeRoot .\inputs\runtime -SevenZip $sevenZip -Label 本地测试
```

脚本按 `neural/Runtime.csv` 核对 10 个外部组件，再加入本次构建的 3 个 DLL，解压核验后输出至 `release/`。仓库不托管这些二进制文件。

## 上游组件

Boscali Summer 与 UI Plus 的裁剪结果包含上游编译代码及资源。仓库提供拂晓的改动和处理工具，无法单靠本仓库重建这些上游资源。渲染扩展使用 Nuclear Option 社区帧生成桥接 v0.5.2 和 [OptiScaler F5](https://github.com/janblade/OptiScaler-F5-DLSSNR-Multipass) v0.1.42（基线提交 `6a873cca`）。[补丁](neural/OptiScaler-F5-061.patch) 和 [上游构建脚本](neural/Build-Native.ps1) 供维护该分支时参考，主插件编译无需执行它们。

发布前请单独核对各上游组件的许可、对应源码及模型分发条件。根目录的 MIT 许可保留了 Boscali Summer 原作者署名，不代表所有外部组件均使用 MIT 许可。
