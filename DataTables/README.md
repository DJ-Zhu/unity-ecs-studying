# 怪物表与关卡 JSON

怪物属性在 `Data/Monsters.xlsx` 的同名 Monsters 子表维护，保存后双击 `Generate.cmd`。波次在 `Assets/ArenaDemo/Resources/ArenaLevels/level_1.json` 直接维护，无需导表。旧 Waves / WaveGroups Excel 及对应生成产物已移除。

`Assets/ArenaDemo/Config/DefaultLevel.asset` 保留场地、基地、圆圈、种子与 `levelId`。运行时按此 ID 加载 `ArenaLevels/level_{id}`，文件内 `levelId` 必须一致。

```json
{
  "schemaVersion": 1,
  "levelId": 1,
  "waves": [
    { "delaySeconds": 5, "groups": [{ "monsterId": 1001, "count": 8 }, { "monsterId": 1002, "count": 2 }] },
    { "delaySeconds": 15, "groups": [{ "monsterId": 1001, "count": 30 }, { "monsterId": 1002, "count": 10 }] }
  ]
}
```

`waves` 与 `groups` 数组顺序就是逻辑顺序，不排序。第一波 delaySeconds 从开局算，其后从上一波计划生成时间算，第二波不等待清场。monsterId 引用怪物表的稳定 ID；count 是正整数。当前只支持 schemaVersion 1。

当前普通怪 24 HP、速度 2、基地 DPS 3；快速怪 18 HP、速度 4.5、基地 DPS 2；攻击距离均为 2.2，快速怪为蓝色、0.8 倍外观。

新增数值怪物时，在 Monsters 增加一行与新 ID，导表后在关卡 groups 引用它。新增关卡时复制 JSON，修改文件名和 levelId，再在基础配置中选择 ID。独特技能仍需要组件与系统。

## 导表流程

`Monsters Excel → Luban → 怪物目录`，与 `ArenaLevels/level_{id}.json → LevelJson` 汇合至 `ArenaContent → 对局 ECS Buffer → 怪物实例组件`。

- `Defines/__beans__.xlsx`：记录结构与字段类型，仅维护 MonsterConfig。
- `Defines/__tables__.xlsx`：登记表名、记录类型、数据文件、主键和导出分组。
- `Defines/__enums__.xlsx`：枚举名称与枚举项。目前没有枚举，因此只提供表头模板。
- `luban.conf`：关联以上三张定义表，数据目录为 `Data`，目标为客户端。
- `Generate.ps1`：先导出至 `Logs/LubanExport/{本次唯一ID}`，Luban 返回成功后复制到 Unity。`-ValidateOnly` 只生成和检查，不发布。
- `Assets/ArenaDemo/Runtime/Generated`：生成代码，不手改。
- `Assets/ArenaDemo/Resources/ArenaTables`：生成 JSON，不作为日常手改入口。
- `Assets/ArenaDemo/Config/DefaultLevel.asset`：选择 levelId，并维护场地、基地和圆圈参数。

`Generate.ps1` 只负责调用 Luban 和复制成功产物，业务结构不写在脚本里。原结构定义此前位于 `Defines/arena.xml`，现已迁入以上 Excel 文件。旧工作簿和 XML 备份位于项目根目录 `Logs/TableSplit/Before/DataTables/`，不再作为导表输入。

## 三张定义表怎么读、怎么改

建议先看 `__tables__`，再按 `value_type` 找到 `__beans__` 中的结构。

### table：哪份数据生成哪个表类

例如 `__tables__` 的 `TbMonster` 行：

- `value_type=MonsterConfig`：每条怪物数据用这个结构解析。
- `input=Monsters@Monsters.xlsx`：读取 `Data/Monsters.xlsx` 内的 Monsters 子表；`input` 相对 `dataDir`。
- `index=id`、`mode=map`：以 id 为唯一主键，可按 ID 查找。
- `read_schema_from_file=false`：字段结构从 `__beans__` 读取，数据表无需重复填写 `##type`。
- `group=c`：客户端导出。`output` 留空，继续生成 `tbmonster.json`。

新增业务表时，在这里增加一行，在 `__beans__` 增加记录结构，并创建对应数据工作簿，无需改生成脚本。

### bean：一条记录有哪些字段

常用列在左侧：B 列 `full_name` 是结构名，C 列 `name` 是字段名，D 列 `type` 是类型，E 列 `comment` 是字段说明。一个结构占多行，仅首行填写 `full_name`，后续行留空，表示继续添加这个结构的字段。

关卡 JSON 中的怪物引用由 `ArenaContent.FromLevel` 对照怪物目录检查，不再由 Luban 波次表引用检查。

给怪物增加字段：在 MonsterConfig 的最后一个字段后增加一行，填写字段名和类型；再在 `Monsters.xlsx` 添加同名数据列并填值。右侧的父类、值类型、别名、标签等高级选项当前均留空。

### enum：枚举有哪些选项

从第 4 行开始填写：B 列 `full_name` 为枚举名，C 列 `flags` 通常填 false，D 列 `unique` 通常填 true；H 列 `name`、I 列 `alias`、J 列 `value` 分别是枚举项名、可选别名、整数值。同一个枚举的后续行只填写枚举项，枚举名留空。

例如定义 `MonsterKind`，第一行项为 `Normal / 普通 / 0`，下一行为 `Fast / 快速 / 1`。需要使用时，在 `__beans__` 把相应字段的类型写成 `MonsterKind`，数据表填写 `Normal` 或其别名。当前没有新增这类业务字段。

保留 `##var`、`##comment` 标记以及 `*fields`、`*items` 表头的合并范围。这些合并范围用于限定子字段列，不要拆开。表头格式依据 [Luban Excel Schema](https://www.datable.cn/docs/schema/excel-schema) 和 [嵌套结构与多行列表](https://www.datable.cn/docs/excel/nested-and-collections)。

只验证而不更新 Unity 数据，在项目根目录运行：

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\DataTables\Generate.ps1 -ValidateOnly
```

Luban 在导表时检查字段类型、重复主键和引用；`ArenaContent` 在开局前检查正数、有限值、颜色、JSON 版本与字段类型、空波/组合、怪物引用、总数溢出和攻击距离。导表成功不等于玩法校验通过，更不等于平衡性合格。配置无效时开局会报告具体错误，已有对局会保留。

运行中的实体只修改自己的 HP、位置等状态，不会回写 Excel 或 JSON。重新导表也不会改变已经创建的对局；下一次开局读取新数据。编辑器内导入会触发 Unity 的正常资源/脚本重载，因此建议退出 Play 后导表。

## 工具版本与来源

- 生成器固定为 [Luban v5.1.0](https://github.com/focus-creative-games/luban/releases/tag/v5.1.0)，位于 `Tools/Luban/Luban`。从官方 `Luban.7z` 解压。
- 发布包 SHA-256：`BAC9A1B8D69CFEAA7EF1D8C67B34A007324D1CD158E0B14294521B3879BA5213`。
- Unity 官方运行库 `com.code-philosophy.luban` 1.2.0，以项目内嵌包放在 `Packages/com.code-philosophy.luban`。来源提交：`061314200e2f03307c4d90b448e1de7b85431905`，仓库 [luban_unity](https://github.com/focus-creative-games/luban_unity/tree/061314200e2f03307c4d90b448e1de7b85431905)。保留原 MIT LICENSE。
- 此发布包目标为 .NET 8；本机已有 .NET 8.0.21 运行时和 .NET SDK 9.0.306。没有新增全局 SDK。
- 官方流程参考：[安装](https://www.datable.cn/docs/guide/install)、[Unity JSON 加载](https://www.datable.cn/docs/guide/load-runtime)、[XML 定义](https://www.datable.cn/docs/schema/xml-schema)。

工具丢失时，从上面的固定版本发布页下载 `Luban.7z`，解压到 `Tools/Luban`，保证 `Tools/Luban/Luban/Luban.dll` 存在。不要把 Luban 的输出目录指向手写 Runtime 源码目录。

这次只建立配置基础。AI 生成候选配置、调用 Unity、收集报告并修复的自动循环尚未接入。

## 程序与测试入口

`LevelJson.Load(id)` 读取 Resources；`LevelJson.Parse(json, id)` 做必要字段与类型检查并返回普通 C# `LevelData`；`LevelJson.Validate(data, id)` 校验内存候选。`ArenaContent.FromLevel(tables, data, id, halfSize)` 组合目录、校验怪物引用后转换为 ECS 所需的平坦数据。两种开局实现继续统一调用 `ArenaContent.Load(LevelConfig)`，加载失败不会清除原对局。

运行时不限制必须 2～5 波或生成数量区间，这些属于 PCG 工具规则。验证入口为 Test Runner 的 `MonsterConfigTests`、`ArenaSimulationTests`、`GenerationContextTests` 和 PlayMode 场景测试。导表只检查怪物表；编译通过仍需真实试玩验证。
