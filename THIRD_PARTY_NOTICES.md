# Third-Party Notices

本仓库原创的 Mod 源码（`src/DuskGuide.cs`）、构建脚本与文档采用 GPL-3.0，见根目录 `LICENSE`。

两份安装压缩包内分发以下未修改的第三方运行库，它们遵循各自原始许可证，不属于本仓库 GPL-3.0 许可范围：

## BepInEx 5

- 文件：`BepInEx/core/*`、`BepInEx.dll` 等随包组件
- 版本：5.4.23.6 (x64)
- 许可证：GNU Lesser General Public License 2.1 (LGPL-2.1)
- 项目主页：https://github.com/BepInEx/BepInEx
- 版权：BepInEx Team 及贡献者

## Unity Doorstop 4

- 文件：`winhttp.dll`、`doorstop_config.ini`
- 许可证：GNU Lesser General Public License 2.1 (LGPL-2.1)
- 项目主页：https://github.com/NeighTools/UnityDoorstop
- 版权：NeighTools 及贡献者

## BepInEx core 内置依赖

`BepInEx/core` 内还包含 HarmonyX、MonoMod、Mono.Cecil 等库，这些库由各自作者按 MIT 等开源许可证发布，版权与许可证归于原项目所有；完整信息请查阅 BepInEx 上游发行包及其仓库。

---

The original Mod source code in this repository is licensed under GPL-3.0. Bundled third-party binaries in the release archives (BepInEx and Unity Doorstop, plus libraries inside `BepInEx/core`) remain under their respective upstream licenses as listed above.