# DUSK HUD Radar

DUSK 的顺序目标雷达 Mod，同时支持经典版与 HD 版。通过 BepInEx 5 注入游戏，在 HUD 上实时指引最近存活敌人、按关卡顺序推进的钥匙与锁门，以及按固定队列逐个发现的秘密地点。

当前版本：**v1.1.0**

在游戏 HUD 上实时指引**距离玩家最近的存活敌人**、**按关卡顺序逐阶段推进的红/蓝/黄钥匙与对应颜色锁门**，以及**按固定队列逐个发现、不来回跳转的秘密地点**。

经典版与 HD 版各有一份独立编译的插件：

| 版本 | 游戏主程序（相对游戏根目录） | Unity 版本 | 交付 DLL |
| --- | --- | --- | --- |
| 经典版 | `Dusk.exe` | 2018.2.8f1 | `bin/classic/DuskNearestGuide.dll` |
| HD 版 | `DLC/DUSK HD/Dusk.exe` | 2018.4.36f1 | `bin/hd/DuskNearestGuide.dll` |

仓库包含源码、编译脚本、两份安装压缩包、实机截图与说明文档。

## 功能

- **红色标记 = 最近存活敌人**：显示 `敌人 xx m`，Boss 显示 `BOSS xx m`。（与 v1.0.0 相同）
- **黄色标记 = 当前顺序秘密**：显示 `秘密 xx m`。进入关卡时把全部尚未发现的秘密按离出生点的距离排成固定队列，只指引队首仍未被发现的秘密；发现一个后才跳转到下一个，不会因为玩家走近别的秘密而中途换目标。
- **青绿色标记 = 当前阶段钥匙/门**：按本关钥匙颜色顺序逐阶段推进，显示 `红钥匙 / 蓝钥匙 / 黄钥匙 xx m` 或 `红锁 / 蓝锁 / 黄锁 / 钥匙锁 xx m`。拿齐当前颜色的钥匙后指引同色锁门，打开这扇门后才进入下一把钥匙，不会在地图上哪把钥匙/哪扇门更近就指哪个。
- 目标在画面内：在目标位置画彩色菱形 + 下方文字标签。
- 目标在画面外或背后：在屏幕对应方向的边缘画同色箭头，标签放在箭头内侧。
- 左上角摘要条：一行显示三类当前目标与距离，例如 `敌人 3.0m  秘密 12m  钥匙 —`；标题卡、暂停等界面下同样避让。
- 多个标签重叠时自动上下避让，不再互相覆盖。
- 按 **F8** 开关全部指引（默认开启，配置持久化），底部显示 1.2 秒 `雷达：开` / `雷达：关`。
- 每 0.2 秒重新扫描一次；敌人死亡、秘密被发现、钥匙被拾取或锁已打开后自动推进。顺序进度（当前钥匙阶段、已锁定的目标、秘密队列）在关卡内保持，不因玩家移动或暂停重置。
- 暂停、死亡、读盘/过场（`Time.timeScale <= 0`）时自动隐藏，恢复后自动显示；退出暂停不会重置当前顺序。切换关卡或玩家重生时重置本关计划。
- 支持高 DPI：按 `Screen.dpi` 把 96 DPI 逻辑像素换算为实际像素。

## 判定规则（基于对实际运行版本 `Assembly-CSharp.dll` 的反编译与实机验证）

### 敌人

- 扫描带 `EnemyTag` 与 `ScarecrowSpawnerTag` 的激活对象；要求对象自身或父级带 `BasicAIScript` 或 `DestructibleObjectScript`，且 `DestructibleObjectScript.myhealth > 0`。
- 已死亡（`myhealth <= 0`）、未激活、无 AI/血量组件的纯触发器（例如部分稻草人刷新触发体积）会被排除；带实际血量/AI 的稻草人刷新体会计入。
- Boss 判定：`BasicAIScript.isboss == true`，或对象带 `BossAIScript`，标签改为 `BOSS xx m`。
- 距离取对象 Collider 上的代表点（无 Collider 时取 `transform + 0.8m`），每次扫描都重新选择最近的一个存活敌人。

### 秘密地点（固定队列，逐个指引）

- 扫描带 `SecretTag` 的激活对象，取 Collider bounds 中心（无 Collider 时取 `transform + 0.5m`）。
- 本关第一次扫描时，把当前全部激活的秘密按到出生点的欧氏距离升序排列，建立固定队列并一直沿用；距离相同时按对象名称排序。
- 每次只从队首开始找第一个仍激活（尚未被发现）的秘密作为唯一目标。秘密触发区被发现后会自行禁用/失效，目标自动移到队列中的下一个。
- 即使玩家贴近其他尚未轮到的秘密，目标也**不会**切换，避免密集秘密之间反复跳箭头。
- 关卡进行中才会激活的新秘密会按离出生点距离追加到队尾，不插队。
- 暂停、死亡不清空队列；切换关卡或玩家重建时重新建立队列。

### 钥匙与锁（按本关顺序状态机）

- 玩家持有状态读取 `WeaponAnimator` 上 `SelectionScript` 的 `haveredkey / havebluekey / haveyellowkey`。
- 钥匙卡拾取物：带 `RedKeyTag / BlueKeyTag / YellowKeyTag` 的激活对象；对应颜色已持有时不计入。
- 颜色锁：扫描全部 `ButtonScript`，要求对象激活、`buttonstate == false`、至少需要红/蓝/黄之一，且所需颜色玩家当前全部持有。单色需求显示 `红锁 / 蓝锁 / 黄锁`，多色需求显示 `钥匙锁`。
- 每关维护一个固定的颜色阶段队列（见下表）。处理当前阶段颜色时：
  1. **尚未持有该颜色**：进入该阶段时锁定离玩家最近的一张该颜色钥匙卡作为目标（之后玩家走向同色另一张钥匙卡也不会改指）；拾取后进入下一步。若场上已没有该颜色钥匙卡且未持有，直接跳过此阶段。
  2. **已持有该颜色**：指引一扇可开启的同色锁门。若同色锁门不止一扇，优先选离“下一把待拿钥匙”最近的锁门，让门指向后续推进方向；没有下一把钥匙时选离玩家最近的一扇。选中后锁定该门，直到 `buttonstate` 变为 `true`（门已打开）或失效，然后推进到下一阶段。
  3. 如果该颜色已持有且该颜色的锁已全部打开，跳过并进入下一阶段；所有阶段完成后显示 `钥匙 —`。
- 因此玩家先拿错/提前拿了后面阶段的钥匙时，轮到该颜色会直接跳过拿钥匙、只指引对应的门；不会在多把不同颜色钥匙之间按距离乱切。
- 距离取 Collider bounds 中心（无 Collider 时取 `transform + 0.8m`）；门与后续钥匙的“远近”为欧氏距离，不做寻路。

#### 各关钥匙颜色顺序表

`R = 红，B = 蓝，Y = 黄`；顺序即“先钥匙 → 对应色门 → 下一把钥匙”。

| 关卡 | 顺序 | 关卡 | 顺序 | 关卡 | 顺序 |
| --- | --- | --- | --- | --- | --- |
| E1M2 | R | E1M3 | R → B → Y | E1M4 | Y → B |
| E1M5 | R → Y | E1M5AndAHalf | Y → R | E1M6-2 | B → R |
| E1M7 | B → R → Y | E1M8 | Y → R → B | E2M1 | B → Y → R |
| E2M2 | Y → R → B | E2M3 | Y → B → R | E2M4 | R → B → Y |
| E2M5 | Y → R → B | E2M6 | R → Y → B | E2M7 | B → Y |
| E2M8 | Y → B → R | E2M9 | Y → B → R | E3M1 | B → R |
| E3M3 | R → Y | E3M4 | Y → R → B | E3M5 | R |
| E3M6 | R → B | E3M7 | R → B → Y | E3M8 | R → Y |

- 表内顺序依据游戏实际关卡数据（遍历全部 29 关导出的钥匙卡/锁/秘密坐标与数量，见 `C:\DuskModTest\levels.json`）以及公开攻略流程综合确定；其中 E1M6-2 实测只有红/蓝两把钥匙，攻略中的 E1M6 数据与实际版本不一致，因此按实际数据定为 B → R。E2M5、E2M6、E2M8、E2M9、E3M1、E3M4、E1M5AndAHalf、E1M3 等缺少逐字流程确认的顺序为按地图坐标与局部攻略推断，如需调整直接修改 `src\DuskGuide.cs` 的 `GetKeyPlanForKey` 表即可。
- 未列出的场景走兜底：按各颜色最近钥匙卡到出生点的距离排序；已持有的颜色也纳入（轮到时会跳过拿钥匙直接找门）。

## 关于官方 SDK（重要）

官方 SDK 目录 `G:\DUSK HD\SDK` 已完整检查：

- `SDK\bin\win_x64\Dusk.exe` 是 Unity 2022.3.2f1 的独立新版引擎构建，游戏逻辑位于 `NewBlood.dll`；它只作为内容包编辑/预览宿主，不是实际发行版的运行环境。
- `MountContent` 中的 `Scripts = 0x20` 只是未使用的枚举位；`TypeCache` 只扫描 `AppDomain.CurrentDomain.GetAssemblies()`；`NewBlood.dll` 内不存在 `Assembly.LoadFrom` / `Assembly.Load` 等动态脚本加载入口。
- SDK 本地内容模板 `SDK\mnt\local\dusk` 只有 `description.xml`、`preview.png`、`palette.lmp` 和 `maps / models / textures / sounds / fonts / movie / music`，没有 `scripts` 目录。`dusk_win.bat` 仅执行 `.\Dusk.exe -logFile ..\..\etc\usr\output.log -skip-dos %*`。

结论：**实时读取敌人/秘密/钥匙并绘制 HUD 的脚本无法由官方 SDK 的本地 Mod 内容格式承载**。实际发行的经典版与 HD 版（Unity 2018）也不含官方 Mod 加载器。因此本 Mod 采用 BepInEx 5.4.23.6（x64）注入实际游戏进程运行，未修改任何原版游戏文件。

`sdk\description.xml` 与 `preview.png` 仅按官方 SDK 模板的元数据格式提供（`<descriptor><title>/<author>/<content>/<summary>/<preview>`），供归档、展示或未来 SDK 支持脚本时复用；**不是可直接挂载到 `SDK\mnt\local` 运行的 SDK 内容 Mod**，本 Mod 也没有在 SDK 目录中放置空壳内容。

## 安装与卸载

### 已安装位置

- 经典版：`G:\DUSK HD\BepInEx\plugins\DuskNearestGuide.dll`
- HD 版：`G:\DUSK HD\DLC\DUSK HD\BepInEx\plugins\DuskNearestGuide.dll`

两个目录已部署 BepInEx 5.4.23.6 运行库与默认配置 `BepInEx\config\com.gugu.dusk.guide.cfg`。

### 手动安装（压缩包）

- [`DUSK 雷达Mod v1.1.0 经典版.zip`](DUSK%20雷达Mod%20v1.1.0%20经典版.zip) → 解压到经典版游戏根目录（与 `Dusk.exe` 同级，覆盖同名文件）。
- [`DUSK 雷达Mod v1.1.0 HD版.zip`](DUSK%20雷达Mod%20v1.1.0%20HD版.zip) → 解压到 `DLC\DUSK HD` 目录（与 HD 版 `Dusk.exe` 同级，覆盖同名文件）。

两个压缩包结构一致，仅插件 DLL 不同：均包含 `doorstop_config.ini`、`winhttp.dll`、`BepInEx\core\*`、`BepInEx\config\com.gugu.dusk.guide.cfg`、`BepInEx\plugins\DuskNearestGuide.dll`、`README.md`、`sdk\description.xml`、`preview.png`。

卸载：删除游戏根目录下的 `winhttp.dll`、`doorstop_config.ini` 以及整个 `BepInEx` 文件夹即可。

## 使用

1. 启动对应版本的 `Dusk.exe`，进入任意关卡。
2. 默认即显示指引，左上角为摘要条，画面内为菱形 + 标签，画面外为边缘箭头。
3. 钥匙/门目标按本关顺序一次只指一个阶段；秘密一次只指队首一个，发现后才切下一个。
4. 按 `F8` 开关全部指引；开关状态写入配置文件，下次启动沿用。
5. 想恢复默认显示：把配置中 `Enabled` 改回 `true` 或删除配置文件后重启游戏。

## 配置

配置文件：`BepInEx\config\com.gugu.dusk.guide.cfg`（首次运行自动生成，压缩包与当前游戏目录均为默认值）。

```ini
[General]
Enabled = true
ShowEnemies = true
ShowSecrets = true
ShowKeys = true
ShowDistance = true
ShowSummary = true
MarkerScale = 1
ToggleKey = F8

[Diagnostics]
VerboseLog = false
```

- `Enabled`：启动时是否显示。
- `ShowEnemies` / `ShowSecrets` / `ShowKeys`：分别开关三类指引（`ShowKeys` 控制整套顺序钥匙/门指引，`ShowSecrets` 控制顺序秘密队列指引）。
- `ShowDistance`：标签是否附带米数。
- `ShowSummary`：是否显示左上角摘要条。
- `MarkerScale`：标记与摘要条整体缩放（代码内限制 0.5 ~ 2.0）。
- `ToggleKey`：Unity `KeyCode` 名称（`F1`-`F12`、`A`-`Z`、`Alpha0`-`Alpha9`、`Space`、`Tab`、方向键等）。
- `VerboseLog`：每 2 秒向 `BepInEx\LogOutput.log` 写入扫描计数与当前目标，排错用。

## 重新编译

`build.ps1` 会分别为经典版和 HD 版编译插件（Roslyn `csc.exe`，`-nostdlib+ -target:library -langversion:latest -optimize+`），输出到 `bin\classic` 与 `bin\hd`；加 `-Install` 时同时复制到两个游戏目录。

```powershell
.\build.ps1
.\build.ps1 -Install
```

默认参数：

- `-ClassicDir 'G:\DUSK HD'`
- `-HdDir 'G:\DUSK HD\DLC\DUSK HD'`
- `-CscPath '<当前 workspace>\tools\roslyn\tasks\net472\csc.exe'`
- `-Source '<脚本目录>\src\DuskGuide.cs'`

脚本会把源文件与引用 DLL 复制到 `C:\DuskModTest\src` / `C:\DuskModTest\refs\classic|hd` 等无空格临时路径后调用 `csc.exe`，避免 Roslyn 在含空格/中文路径上的命令行解析问题。引用集合：`mscorlib.dll`、`System.dll`、`System.Core.dll`、`UnityEngine.dll`、`UnityEngine.CoreModule.dll`、`UnityEngine.PhysicsModule.dll`、`UnityEngine.IMGUIModule.dll`、`UnityEngine.TextRenderingModule.dll`、`Assembly-CSharp.dll`、`BepInEx.dll`。

## 已做的实机验证

测试使用独立的测试插件 `DuskTestHarness`（只在测试目录使用，**不随最终 Mod 交付、已从游戏目录移除**）：自动加载指定关卡、每帧设置 `PlayerHealthManagement.godmode = true` 并在低血量时补血、`-duskfreeze` 冻结 AI 以拍摄无受击遮罩的截图；`-duskseqtest` 用于在 E1M3 依次模拟禁用秘密、发钥匙、开门，验证顺序状态机。正式 Mod 本身**不包含**无敌、锁血或任何战斗修改。

### v1.1.0 顺序逻辑验证

| 版本 | 测试 | 结果 |
| --- | --- | --- |
| 经典版 | E1M3 初始 | `keyTarget='红钥匙' pickup 130.0m`（更近的黄钥匙 74m 不再被优先）；第一个秘密 `SecretTrigger (1) 60.5m` |
| 经典版 | E1M3 `-duskseqtest` 秘密队列 | 依次禁用当前秘密后：`60.4m → 74.3m → 119.3m`，按出生点距离固定顺序逐个推进 |
| 经典版 | E1M3 `-duskseqtest` 钥匙/门状态机 | `红钥匙 → 红锁 90.4m → 蓝钥匙 92.0m → 蓝锁 131.3m → 黄钥匙 73.9m → 黄锁 29.2m → 无目标(none)`，严格按 R→B→Y 阶段推进 |
| 经典版 | E1M3 `-duskhold rby`（三色钥匙全持有） | 仍优先 `红锁 90.4m`，没有跳到更近 29m 的黄锁；截图见 `screenshots\classic_e1m3_redlock.png` |
| 经典版 | E1M7 初始 | `蓝钥匙 177.6m`（更近的黄钥匙约 100m 仍按 B→R→Y 先指蓝）；截图 `classic_e1m7_sequence.png` |
| 经典版 | E1M8 初始 | `黄钥匙 8.0m`（顺序 Y→R→B） |
| 经典版 | E2M1 初始 | `蓝钥匙 36.6m`（17 个蓝钥匙拾取物中锁定最近的一张，顺序 B→Y→R） |
| 经典版 | E2M4 初始 | `红钥匙 57.2m`（顺序 R→B→Y） |
| HD 版 | E1M8 初始 | 摘要 `敌人 6.5m  秘密 16m  黄钥匙 8.0m`；日志 `keyTarget='黄钥匙' kind=pickup dist=8.0m`；截图 `hd_e1m8_sequence.png` |

### v1.0.0 既有功能回归（本次仍保留）

| 版本 | 关卡/操作 | 结果 |
| --- | --- | --- |
| 经典版 | E1M1 | 扫描 26 敌 / 6 秘密 / 0 钥匙；摘要 `敌人 16m 秘密 12m 钥匙 —`，屏幕内菱形与标签正常 |
| 经典版 | E1M1 按 Esc 菜单 | 打开 DUSK 主菜单后指引全部自动隐藏，返回游戏恢复 |
| 经典版 | E1M1 转身 180° | 屏幕外红色敌人箭头与黄色秘密箭头方向正确 |
| 经典版 | E2M10 | 唯一敌人 `crocman`（Boss，17000 HP）；摘要 `BOSS 52m 秘密 29m 钥匙 —`，画面内秘密标记、屏幕外 BOSS 箭头正常 |
| 经典版 | 按 F8 | HUD 隐藏，配置 `Enabled` 被写为 `false` |
| HD 版 | E1M1 | 26 敌 / 6 秘密；摘要 `敌人 16m 秘密 12m 钥匙 —`，HD 贴图/武器下正常 |
| 两版 | 遍历关卡数据 | 用测试 Harness 遍历 29 关导出全部钥匙拾取物、锁坐标与需求、秘密坐标；扫描计数与关卡实际对象一致（详见 `C:\DuskModTest\levels.json`） |

## 文件结构

```text
DUSK 雷达Mod\
├─ src\DuskGuide.cs             正式 Mod 源码（C#，BepInEx 5 插件，不依赖 Harmony）
├─ bin\classic\DuskNearestGuide.dll   经典版编译产物 v1.1.0
├─ bin\hd\DuskNearestGuide.dll        HD 版编译产物 v1.1.0
├─ sdk\description.xml          官方 SDK 元数据格式说明（不可直接作为 SDK 内容加载）
├─ preview.png                  预览图（1280×720，取自 HD 版 E1M8 顺序指引画面）
├─ screenshots\                 实机截图（经典版 7 张、HD 版 2 张）
├─ build.ps1                    双版本编译脚本
├─ README.md                    本文件
├─ LICENSE                      GPL-3.0 许可证
├─ THIRD_PARTY_NOTICES.md       随包分发的第三方组件许可说明
├─ DUSK 雷达Mod v1.1.0 经典版.zip
└─ DUSK 雷达Mod v1.1.0 HD版.zip
```

## 许可证

本仓库原创源码与文档采用 [GPL-3.0](LICENSE) 许可证。

安装压缩包内附带的 BepInEx、Doorstop 等第三方组件遵循各自原始许可证，详见 [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md)。

## 已知限制

- 只对本机实际安装的两个游戏版本（经典版 Unity 2018.2.8f1、HD 版 Unity 2018.4.36f1）验证；其他重打包版本不保证。
- 钥匙颜色顺序是每关写死的表，不是从门拓扑或可达性动态求最优路线；未列关卡按离出生点最近的钥匙颜色兜底。部分关卡顺序为根据地图坐标/攻略推断（见上文顺序表说明），可能与实际最佳路线有差异。
- 同色有多张钥匙卡时只锁定进入阶段时离玩家最近的一张；同色有多扇门时按距下一把待拿钥匙的欧氏距离选一扇并锁定，不做寻路或门后收益判断。
- 秘密顺序按离出生点距离固定排序，不一定是最短清图路线，但能保证“一次只指一个、发现后才切下一个”，不会在密集秘密间乱跳。
- 颜色锁依据 `ButtonScript` 的 `needred / needblue / needyellow` 判定，不覆盖非 `ButtonScript` 的特殊机关。
- 正式 Mod 不含无敌；测试用 Harness 不随包分发，也不应放入游戏目录。
- 游戏内按 `Escape` 打开菜单会隐藏指引（已截图验证）；死亡状态与读盘状态按同一逻辑（`PlayerHealthManagement.iamdead`、`Time.timeScale <= 0.0001`）隐藏，未单独留存截图。