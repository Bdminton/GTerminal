# GTerminal — Casualties Unknown 图形化终端
这是全程 Vibe coding的产物！不喜欢使用 Vibe coding产物的人请忽略此仓库！
> English: [README.en.md](README.en.md)


把游戏本体的开发者控制台（`ConsoleScript`）做成一个**图形窗口**：命令列表、中文说明、参数表单、历史收藏。

---

## 如何安装
1.首先你得有游戏本体 

2.然后在Github上找到BepInEx的文档，下载合适自己电脑的版本
（一般来讲都是下载带有"Win"/"Windows"/"x64"等字样的最新的版本）

> 要是不放心的话就下载下面链接里面的 BepInEx 5.4.23.6 或 BepInEx 5.4.23.5
> (这个mod是在这2个版本的基础上写的)
> https://github.com/BepInEx/BepInEx/releases

3.把下载好的BepInEx放到你的游戏文件夹里面
（比若说你的steam安装在D盘，那游戏目录一般就是`D:\Program Files (x86)\Steam\steamapps\common\Casualties Unknown`，就是和那个CasualtiesUnknown.exe在同一个文件夹下面）

4.下载我的最新的GTerminal文件夹

5.然后把里面的GTerminal文件夹放到 `*\BepInEx\plugins` 下面

6.然后就安装好啦，玩得开心~


卸载：删掉 `BepInEx\plugins\GTerminal\` 整个文件夹即可，其他的就不用动了。

---

## 功能

| 功能 | 说明 |
|---|---|
| 图形化窗口 | 按 `~` / `F8` 打开，或使用世界里的 Terminal 建筑 |
| 命令列表 | 自动读取游戏 + 已装 mod 注册的全部命令（本体 / 联机 / CUCoreLib 分来源标注） |
| 中文说明 | 内置 130+ 条命令与参数的中文翻译，界面显示译文并附原文 |
| 参数表单 | 布尔出格子、候选值少出格子、候选值多出可搜索列表（`spawn` 的 561 个物品带中文名） |
| 搜索与排序 | 名字命中优先于说明命中；搜索词高亮 |
| 历史与收藏 | 自动记录最近 120 条，可收藏、可清空 |
| 输出区 | 全部/仅错误、关键词过滤、复制、清空、导出 txt |
| 布局可调 | 右下角三角拖拽改窗口，两条分隔条分别调三块面板 |
| 分辨率自适应 | 以 1080p 为基准自动缩放字号与窗口 |
| 设置面板 | 字号、字体、语言、按键显示，全在界面里改 |
| 中英双语 | auto 跟随游戏语言，也可手动切中文 / English |

---

## 前置要求

- **Casualties: Unknown**（测试版本 1.0.2，Unity 2022.3.62f3）
- **BepInEx 5.4.x**（Mono / x64）——没装 BepInEx 时本插件不会加载

可选（装了会自动识别并在列表里标注来源）：

- Casualties Together / CasualtiesMP 5.5.x
- CUCoreLib 1.2

---

## 使用

完整说明见 [USAGE.md](USAGE.md)，这里只列最常用的：

| 操作 | 效果 |
|---|---|
| `~` / `F8` | 打开 / 关闭窗口 |
| 顶部输入框打字 | 实时筛选命令（取首个词） |
| 回车 | 执行（首词是完整命令名时） |
| `Tab` / `Shift+Tab` | 切换选中命令 |
| `Esc` | 关面板 → 再按关窗口 |

> 窗口打开时会屏蔽玩家输入（借用 `ConsoleScript.active` 门闩），人物不会乱跑。

---

## 配置

`BepInEx\config\casualtiesunknown.gterminal.cfg`

| 键 | 默认 | 说明 |
|---|---|---|
| `ToggleKey` | `BackQuote` | 主开关 |
| `FallbackKey` | `F8` | 备用开关 |
| `FontName` | `Microsoft YaHei` | 界面字体 |
| `FontSize` | `14` | 1080p 基准字号（按屏幕高度自动放大） |
| `WindowRect` | `160,70,800,515` | 1080p 虚拟坐标，显示时按分辨率缩放 |
| `ListWidth` / `LogHeight` | `0` | 面板尺寸，0=自动；拖动分隔条会自动写入 |
| `Language` | `auto` | 界面语言：`auto` / `zh` / `en` |

---

## 从源码编译

需要 **.NET SDK 8+**（只用它自带的 Roslyn 编译器，不联网、不需要 NuGet）。

```powershell
# 方式一：把仓库放在游戏目录里
powershell -ExecutionPolicy Bypass -File tools\build-gterminal.ps1

# 方式二：仓库在别处，指定游戏目录
powershell -ExecutionPolicy Bypass -File tools\build-gterminal.ps1 -GameDir "D:\Steam\steamapps\common\Casualties Unknown"
```

产物在 `out\GTerminal.dll`，复制到 `BepInEx\plugins\GTerminal\` 即可。

编译时**只引用**游戏的 `Assembly-CSharp.dll` 和 UnityEngine 模块，不会复制或分发任何游戏文件。

### 改翻译

翻译源是 `GTerminal\data\translations.tsv`（`英文原文 <TAB> 中文译文`），改完运行：

```powershell
powershell -ExecutionPolicy Bypass -File tools\gen-translations.ps1
```

会重新生成 `GTerminal\src\Translations.cs`。

---

## 项目结构

```
GTerminal/
  src/
    Plugin.cs              插件入口：配置、Harmony 补丁、接管 ~ 键
    TerminalWindow.cs      窗口主体：布局、列表、详情、日志、执行
    TerminalWindow.Form.cs 参数表单、取值弹窗、设置面板
    ModSupport.cs          已装 mod 检测
    HistoryStore.cs        历史/收藏持久化
    CommandSources.cs      命令归属表（生成物）
    Translations.cs        翻译词典（生成物）
  data/
    translations.tsv       翻译源（可编辑）
tools/
  build-gterminal.ps1      编译
  gen-translations.ps1     由 tsv 生成 Translations.cs
  gen-command-sources.ps1  由提取结果生成 CommandSources.cs（需本地反编译数据）
```

---

## 已知限制

- Unity IMGUI 对中文输入法支持一般：`talk` / `log` 这类中文文本参数建议先写好再粘贴
- 命令表由游戏在 `Start()` 里注册，主菜单极早期可能为空，进一次场景即可
- 只读游戏公开 API，游戏大版本更新后可能出现命令表变化

---

## 免责声明

- 非官方插件，与游戏作者无关
- 使用风险自负；建议先在存档副本上试
- 代码：MIT 许可（见 LICENSE）；游戏本体与其中文本的版权归原作者所有
