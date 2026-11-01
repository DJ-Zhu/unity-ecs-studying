# 怪物配置与 ECS 数据流

本阶段把怪物属性、混合波次和导表流程接通，不增加独特技能。学习重点是配置与实例的边界，其余加载、映射和导表代码可以按工具使用，不要求重新手敲。

## 数据属于哪里

| 数据 | 所属位置 | 谁修改 |
| --- | --- | --- |
| 某种怪物的初始 HP、速度、DPS、攻击距离 | Excel 的 Monsters；导出后为 MonsterConfig | 开发时修改配置 |
| 某关第几波、等多久 | 关卡 JSON 的 waves 数组 | 开发时修改配置 |
| 每波哪种怪、多少只 | 关卡 JSON 的 groups 数组，通过 monsterId 引用 | 开发时修改配置 |
| 本局怪物定义、波次、组合 | 对局实体上的 EnemyDefinition、Wave、WaveSpawn 三种 Buffer | 开局复制，局内按只读约定使用 |
| 这只怪的当前/最大 HP、位置、运行属性 | Health、LocalTransform、EnemyStats | 相应 ECS 系统 |
| 这只怪的类型、颜色和缩放 | EnemyType、EnemyAppearance | 生成时初始化，ArenaView 读取 |
| 已生成几波、随机状态和胜负 | GameState | 刷怪、死亡、胜负系统 |

配置是类型初值，实例是运行状态。受伤不会修改怪物表；将来减速或强化应改变实例属性，基础配置仍用于解释和重建初值。出生位置由随机采样计算，不属于怪物类型定义。

## 读取链路

1. `ArenaBootstrap` 开局先调用 `ArenaContent.Load`，加载 Luban 怪物目录与对应 ArenaLevels 关卡 JSON，通过 LevelJson 解析并由 FromLevel 合并校验。成功后才退出旧对局。
2. `ArenaContent.WriteTo` 将普通 C# 数据复制到本局 Entity 的三个 Buffer。原版和练习版入口共用这部分，已有生命周期结构保持不变。
3. `WaveSpawnSystem` 到时间后读取 Wave 对应的组合范围，通过 `DefinitionIndex` 读取怪物初值。创建实体后，将这些初值复制到实例组件。
4. 移动、范围伤害、死亡清理、攻击和胜负系统继续操作组件。它们不访问 Excel、Resources 或 Luban Tables。
5. `ArenaView` 从实例读取外观和位置。两种怪物共用同一套表现同步，不按 ID 写分支。
6. `ExitMatch` 通过 ArenaOwned 清理本局实体，Buffer 同时释放。重开重新读配置并恢复原种子。

### 为什么是三个 Buffer

Entity 的 Buffer 是平坦数组，不把 managed 数组嵌套进 ECS 组件。Wave 保存 `FirstSpawn + SpawnCount`，表示这一波在 WaveSpawn Buffer 中占哪一段；WaveSpawn 保存定义下标和数量。EnemyDefinition 保存本局需要读取的属性数据。

例如第一波 `FirstSpawn=0, SpawnCount=2`：读组合 0（普通怪 8 只）与组合 1（快速怪 2 只）。第三种属性怪只需要再加一组数据。这里的定义下标仅用于本局，外部引用始终使用稳定的怪物 ID。

当前类型和波次数量很少，用 Buffer 方便观察和修改。是否用 BlobAsset 主要取决于只读配置的规模与共享需求；是否用 Jobs 则取决于系统计算量和性能测量，它们是两个独立选择。默认关卡共 50 只怪物，目前先保留直接遍历。

## 如何修改

怪物属性在 `DataTables/Data/Monsters.xlsx` 修改，保存后运行 `DataTables/Generate.cmd`。字段结构继续在 `DataTables/Defines/__beans__.xlsx`、`__tables__.xlsx`、`__enums__.xlsx` 维护，目前只有 MonsterConfig / TbMonster。

波次在 `Assets/ArenaDemo/Resources/ArenaLevels/level_{id}.json` 修改。`LevelConfig.levelId` 选择文件，文件内 ID 必须匹配。waves 和 groups 数组保留逻辑顺序，不按怪物 ID 重排。完整 JSON 示例、字段和错误条件见 `DataTables/README.md`。

第三种数值怪只需增加 Monsters 行、导表，再在 JSON group 引用新 monsterId，无需移动系统分支。未来 PCG 可构造普通 C# `LevelData`，通过 `ArenaContent.FromLevel(tables, data, expectedLevelId, halfSize)` 走同一套校验和转换；`LevelJson.Parse` 用于字符串候选，拒绝缺字段和错误类型。生成、报告与修复循环尚未实现。当前运行时仅检查可运行性，2～5 波等生成约束仍属于 PCG 规则层。

## 扩展边界

- 新的属性组合：改配置。
- 新的行为，例如召唤、远程攻击：新增该行为需要的数据组件和处理系统，再扩充配置到组件的转换。
- 新的外观资源：修改表现配置和 ArenaView 的创建方式。
- 不要求所有敌人都拥有所有技能字段，也没有为每个 ID 建一个子类。
- 当前没有玩家存档或配置热更新；对局中不会写回配置。

## 本次顺手修正的复现问题

刷怪系统以前每帧调用 Random(seed/state) 构造函数；构造函数本身会推进状态。现在直接恢复保存的 state，只有采样时推进。相同种子与配置下，等待期间经历的帧数不会改变出生序列。该保证针对生成序列；完整战斗结果仍可能受帧步长影响。

## 迁移前历史验证（2026-10-22）

- 19 项 EditMode 测试全部通过，包括原有规则、多怪物属性复制、8 种无效配置、仅添加数据的第三种怪物，以及一次跨过两波/160 个时间步的出生序列一致性。
- 两套开局实现和资源清理的 49 项检查全部通过，包括重复退出、保留种子重开、无效关卡 ID 不清除旧对局。
- 实际场景 PlayMode 通过：第一波 5.0029 秒，第二波 20.0050 秒；第 37.0507 秒消灭 50 只并获胜，基地剩余 115.79；不攻击在 24.7650 秒失败。R 输入与 HUD 重开入口均通过。
- 1920×1080 截图已检查，场地完整，橙红普通怪与蓝色快速怪可区分。
- Windows 自带 PowerShell 的导表入口已验证。无效怪物引用 999999 会使 Luban 返回失败，已发布 Unity 数据未变化。
- 自动试玩最初在键盘重开步骤失败；测试补上编辑器失焦时的输入路由与等待输入消费，并在结束时恢复设置后，完整流程通过。未改变游戏的键盘处理逻辑。

报告：`Logs/MonsterConfigSetup/`；实际试玩文字记录与截图：`Logs/ArenaValidation/`。尚未验证独立打包、资源热更新或 AI 自动修复循环，这些不属于本次配置接入范围。
