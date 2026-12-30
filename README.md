# Stardew Data Collector

**把单人游戏过程记录成可校验的结构化数据，用于模仿学习和行为分析。**
A standalone SMAPI mod for collecting structured single-player demonstrations in Stardew Valley. [English quick start](#english-quick-start) · [数据格式](docs/FORMAT.md) · [验证记录](docs/VALIDATION.md)

从一条按键事件出发，可以查到当时的游戏刻、人物位置、朝向、体力和选中物品，再按事件顺序查看背包、箱子或机器随后发生了什么。采集器不推断玩家意图，不给动作打分，不执行游戏操作。没有截图、视频、回放、模型或后台服务。

**[v0.1.1 正式版下载](https://github.com/zalataraglados-prog/StardewValley-DataCollector/releases/download/v0.1.1/StardewDataCollector-0.1.1.zip)** · [PolyForm Noncommercial 1.0.0](LICENSE)

## 许可 / License

Copyright (c) 2026 zalataraglados-prog

本项目采用 [PolyForm Noncommercial License 1.0.0](LICENSE)，公开提供源码，供非商业使用。商业使用、转售和收费整合包请事先联系权利人另行授权。许可对教育机构、公共研究机构等规定了特定的允许用途。再分发须遵守许可中的通知要求，具体范围以[官方条款](https://polyformproject.org/licenses/noncommercial/1.0.0)为准。

Source available under the [PolyForm Noncommercial License 1.0.0](LICENSE). For commercial use or resale outside the permitted purposes, obtain separate permission from the copyright holder. Include the license or its URL and any required notices when redistributing.

## 安装与第一次采集

在 Windows 11、星露谷物语 1.6.15、SMAPI 4.5.2 单人模式下验证。建议先用测试存档试录一分钟。

1. 从 [Releases](https://github.com/zalataraglados-prog/StardewValley-DataCollector/releases) 下载 `StardewDataCollector-0.1.1.zip`，解压到游戏的 `Mods`。确认有 `Mods/StardewDataCollector/manifest.json`、同目录的 DLL 和 `LICENSE.txt`。只需这一个 Mod 和 SMAPI。
2. 通过 SMAPI 启动并载入单人存档。默认关闭录制。在 **SMAPI 控制台**输入 `sdc_start morning`。走几步，打开背包，再输入 `sdc_mark backpack` 添加标记与快照。
3. 输入 `sdc_stop`，等控制台出现 `Sealed`。用 `sdc_status` 查看状态。成品位于 Mod 下的 `Recordings/session-…/`。更新或删除 Mod 前先备份录制目录。
4. 可选校验使用 Python 3.10+，从本仓库下载 [verify.py](tools/verify.py)，运行 `python verify.py "完整的单次 session 目录路径"`。输出 `OK` 表示清单、文件哈希、事件顺序和快照关联通过检查。没有完成清单的目录应排除。

## 采集范围

| 记录 | 内容 |
| --- | --- |
| 输入与人物 | SMAPI 按键变化时的按下、保持、释放及光标，人物所在格、朝向、工具栏选择和工具使用状态的变化 |
| 事件 | 换图、时间、菜单、背包、当前地图物体与地形列表变化、箱子、掉落物、近处机器、出货箱与结算菜单 |
| 快照 | 时刻与天气、玩家属性和背包、任务与好感度、当前地图及农场的物体、地形、作物与角色 |
| 文件 | JSONL 事件流、JSON 快照、带 SHA-256 的完成清单。按游戏日分段，同一轮录制通过 `run_id` 关联 |

每次开始、手动标记和在世界就绪时手动停止都会采集快照。另有换图、整点和日终触发。快照仅覆盖所列状态，不含完整存档或全世界逐帧状态。输入与结果的时间相邻性不能证明因果关系。多人和分屏不在支持范围内。

## 配置和隐私

首次运行后退出游戏，编辑 Mod 目录中的 `config.json` 并重启。

| 配置 | 默认 | 作用 |
| --- | --- | --- |
| AutoStart | false | 载入单人存档后自动开始。手动停止后等下次读档再自动开始 |
| CaptureInputs | true | 录制期间采集游戏按键和对应光标。关闭后仍采集人物与环境变化 |
| ToggleKey / MarkKey | None / None | 可分别设为 `F8` 和 `F9`，用于启停和标记。请避开其他游戏快捷键，采集器不会拦截按键 |
| HourlySnapshots / SnapshotOnWarp | true / true | 整点或换图时采集快照。大型农场如有停顿或磁盘压力，可关闭这两项 |
| OutputRoot | Recordings | 相对 Mod 目录或自选绝对路径。建议用本地非同步目录 |

文件只写入配置的目录。采集器不联网。输入采集会跳过已识别的文字输入和聊天状态，但其他 Mod 的自定义文本框可能无法识别。公开数据前检查按键、标签、标记、角色标识、地图和物品 ID。涉及敏感输入时请先停止录制。不要提交个人录制文件或游戏资源。

## English quick start

Install SMAPI and unpack the release ZIP in `Mods`. Tested on Windows 11 with Stardew Valley 1.6.15 and SMAPI 4.5.2. Load a single-player save and run `sdc_start [label]`, `sdc_mark <text>`, `sdc_status` and `sdc_stop` in the SMAPI console. Wait for **Sealed**. Recordings are off by default. No other mod, service, screenshot capture or model is required.

Each folder under `Mods/StardewDataCollector/Recordings` contains JSONL events, structured state snapshots and a completion manifest. Run `python tools/verify.py "<session folder>"` from this repository before ingestion. The check covers file integrity and ordering only. Review inputs and identifiers before sharing. Set `CaptureInputs` to false to omit button and cursor events. Back up recordings before replacing the mod.

## 从源码构建 / Build

Use the .NET 8 SDK, Python 3.10+ and a local game installation with SMAPI. Set `GamePath` to the game directory if auto-detection fails. Run from the repository root.

```sh
dotnet restore src --locked-mode
dotnet build src -c Release --no-restore
dotnet restore tests --locked-mode
dotnet test tests -c Release --no-restore
python -m unittest discover -s tests -p "test_*.py"
python tools/package.py
```

The build does not deploy to the game. The package in `artifacts/` includes the manifest, the collector DLL and the full license text.
