# 读取采集数据

一个 `session-…/` 是一个独立数据段。只读带 `session-manifest.json` 且通过 [verify.py](../tools/verify.py) 校验的目录。每次启动录制生成一个 `run_id`。持续录制时，新的一天创建新段，序号从 1 开始。不要按文件名或文件修改时间推算事件顺序。

| 文件 | schema_version | 关联方式 |
| --- | --- | --- |
| session-manifest.json | sdv.session.v1 | session_id、run_id、label、stop_reason、event_count，以及事件流和快照的路径、字节数与 SHA-256 |
| events.jsonl | sdv.event.v1 | UTF-8，每行包含 session_id、sequence、event_type、recorded_at_utc、payload |
| snapshots/snapshot-00001.json 等 | sdv.snapshot.v1 | session_id、sequence、reason、recorded_at_utc 与 snapshot_captured 事件相同，数据在 state |

## 如何对齐输入与状态

使用 `(session_id, sequence)` 唯一定位事件。同一游戏刻可能有多条事件。UTC 为采集时间，`game_tick` 为游戏更新刻，`time` 为游戏内时钟。菜单和过场可能暂停游戏时钟。事件的 `payload.game_anchor` 或 `payload.game_tick` 提供时间锚点。世界未就绪时，锚点可能只有 `world_ready=false`。

下例在仓库根目录执行，输出每次按键变化对应的最近一份已记录快照及当时的人物位置。替换目录名即可。

```python
import json
from pathlib import Path
from tools.verify import verify

root = Path("Recordings/session-example")
verify(root)
snapshot = None
with (root / "events.jsonl").open(encoding="utf-8") as stream:
    for line in stream:
        event = json.loads(line)
        payload = event["payload"]
        if event["event_type"] == "snapshot_captured":
            snapshot = payload["path"]
        elif event["event_type"] == "input_changed":
            a = payload["game_anchor"]
            print(event["sequence"], snapshot, a["location_id"], a["tile_x"],
                  a["tile_y"], payload["pressed"], payload["released"])
```

快照与输入可能相隔多个游戏刻。不能把稍后的快照直接当作模型决策时已知的状态。没有按键变化时不会连续采样光标。标记是用户提供的文本，不能据此认定动作成功。

## 事件索引

| event_type | payload 要点 |
| --- | --- |
| session_started / session_completed | 游戏、SMAPI 和采集器版本及配置 / 停止原因与快照数 |
| snapshot_captured / marker | 文件路径与触发原因 / 文本标签 |
| input_changed | pressed、held、released，及 cursor 屏幕像素、地图格、交互格 |
| pose_changed | 人物所在格、朝向、当前栏位或工具使用状态发生变化时的 game_anchor |
| time_changed / saving | 时钟前后值 / 保存边界 |
| semantic_boundary | reason 区分 location_changed、inventory_changed、menu_changed、objects_changed、terrain_changed |
| chest_inventory_opened / chest_inventory_changed | 可确认的普通或大箱子首次打开时的非空槽位 / 变化与相关物品余量 |
| debris_list_changed | 可识别物品的添加或移除，数量依据和位置。数量未知时保留 null |
| machine_state_observed | 当前地图人物周围横纵各两格内的机器，记录前后状态、持有物与就绪时间 |
| shipping_bin_observed | 农场或岛上农场的出货箱。注意区分全量槽位和差异，pending_settlement_value 为待结算估值 |
| shipping_settlement_observed | 结算菜单可读的总价、明细和单价。读取不到的字段保留 null |

机器第一次进入观察范围时可能只有后值。`before_known=false` 不表示机器此前为空。引用编号只在段内用于关联。物体列表变化不代表一切内部字段变化。不要将掉落物消失直接标作玩家拾取。

## 跨夜与结算

游戏进入下一天后，上一晚的出货结算页可能仍然可见。从 v0.1.1 开始，同一轮录制以页面实例去重，每个页面只产生一条 `shipping_settlement_observed`。不同日期即使物品和金额相同也会分别记录。合并历史版数据或手动启停的多轮数据时，可按 `payload.settlement.page_id` 识别重复观察。不要按金额或日期去重。

分段边界是 `DayStarted`。在这之前，游戏可能已更新日期，`saving` 和菜单事件可能携带次日日期。需要确定游戏内日期时请读取事件自身的时间锚点。

## 快照边界

`state` 包含 game_anchor、player_detail、player、world、current_location 和 farm。当前位置就是农场时 farm 为 null，农场数据已在 current_location。物品以 qualified_item_id、stack、quality 和运行时类型描述。作物记录生长阶段、阶段天数、死亡和成熟标记，土壤状态为游戏原始数值。地图仅记录对象、地形要素与角色，未导出地图素材、完整碰撞层或每个容器的全部内容。

清单在事件流收尾和文件摘要计算完成后才生成。写入失败或队列溢出时该段不应进入训练集。校验仅能发现文件和关联异常，无法证明没有漏掉未触发事件的行为、验证标签质量或认证数据来源。
