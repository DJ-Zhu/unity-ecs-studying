# 圆域 · 守卫基地

Unity ECS 小型学习试玩，使用 Unity 6000.6.1f1 和 Entities 6.6.0。

## 打开与操作

1. 打开 `Assets/ArenaDemo/Scenes/ArenaDemo.unity`，或菜单 **Arena Demo > Open Playable Scene**。
2. Game 窗口选择 **Full HD (1920x1080)**，点击 Unity 的 Play。
3. 移动鼠标控制绿色圆圈，无需点击。鼠标投射到场地之外时停止伤害。
4. **R** 或右侧“重新开始”按钮重开；沿用配置中的种子。

中央青色立方体是基地，橙红色为普通怪，较小的蓝色为快速怪，受圆圈影响时变黄。界面显示基地血量、波次、存活/消灭数、倒计时和胜负。

关卡资源：`Config/DefaultLevel.asset`，已挂在场景 `Arena Demo` 对象的 `ArenaBootstrap.config` 上。
默认 50×50 场地；半径 5；基地血量 200；圆圈每秒伤害 12；种子 20260918。普通怪为 24 HP、速度 2、基地 DPS 3；快速怪为 18 HP、速度 4.5、基地 DPS 2；攻击距离均为 2.2。
第一波等待 5 秒生成 10 只，第二波在上一波计划时间之后 15 秒生成 40 只。按对局游戏时间计算，第二波不等待第一波清空。

怪物属性在项目根目录 `DataTables/Data/Monsters.xlsx` 维护，保存后运行 `DataTables/Generate.cmd`。关卡波次直接编辑 `Resources/ArenaLevels/level_1.json`：第一波 8 普通 + 2 快速，第二波 30 普通 + 10 快速；数组顺序就是生成顺序。`DefaultLevel.asset.levelId` 选择对应的 `level_{id}.json`。Luban 定义表现在仅维护怪物。字段、加载校验和新增关卡说明见 [导表与 JSON 说明](../../DataTables/README.md) 及 [怪物配置与 ECS 数据流](Docs/怪物配置与ECS数据流.md)。

## 召唤师行为树试玩

打开 **Arena Demo > PCG > 手动试玩候选关卡**，选择 [一波一只召唤师的手写样本](../../Pcg/Examples/summon-interrupt-playtest.json)。开局第 2 秒出现一只紫色召唤师。先把圆圈移开，看橙色读条走满，两侧会各出现一只普通怪。按 R 重开，等橙条出现后覆盖召唤师约 0.3 秒，看到蓝色眩晕标记就移开圆圈，可以看到它原地停留 4 秒。

读驱动逻辑时，从 `BehaviorTreeSystem.OnCreate` 看四个节点的优先级，再看 `OnUpdate` 如何把每只实体自己的 `SummonState` 传给根节点。跟进 `PrioritySelector.Tick` 可以看到每帧何时尝试下一分支、何时停止。施法完成后，`SummonSpawnSystem` 在死亡清理后消费存活施法者的召唤请求。灰盒调参入口在 `SummonComponents.cs` 的 `SummonSkillConfig.Graybox`。

## 从哪里开始学

PCG 工作台入口为 **Arena Demo > PCG > 关卡生成与静态校验**。步骤①开窗时自动获取缺失的 Context，空白 Intent 补模板。先确认摘要，展开「上下文参数与原始 JSON」可调参、查看或复制 JSON。修改参数后点击「重新获取上下文」；菜单与 MCP 共用参数和 C# 实现。详见 [生成上下文工具](Docs/生成上下文工具.md)。

工作台步骤②填写需求与 Intent。Intent v2 支持按波怪物数量/占比和跨波数量递增，文字偏好交给 AI 解读。检查约束并复制 AI 生成 Prompt，把外部 AI 返回的候选贴入步骤③。输入检查报告与候选静态报告独立显示。使用方式及三波实际样例见 [Intent 到配置初稿](Docs/Intent到配置初稿.md)。

工作台步骤③粘贴、导入或另存候选 JSON，使用 Context、Intent 校验并保存独立输入快照。报告展示状态和结构化违规，原始 JSON 可展开复制。项目根目录 `Pcg/Examples/` 有错误/修正示例；详见 [操作与验收说明](Docs/PCG候选静态校验.md)。

工作台步骤④在候选被拒绝时展开。C# 保存运行记录并锁定需求、Intent、Context 和当前候选，使用独立返修候选框提交，最多接受两次修复；每次同步步骤③。通过、重复候选、次数耗尽或输入/工具异常时结束。在「历史返修记录」中按 ID 加载或刷新当前记录，ready 时只能刷新。ready 和终态均可「退出当前返修」，只解除窗口关联，归档、运行状态与剩余次数保留，可按原 ID 恢复。退出后重新静态校验。单次修复通过 MCP/CLI 的 `pcg_prepare_repair` 准备。见 [有限修复的记录与停止](Docs/有限修复的记录与停止.md)。

新 Codex 会话可直接说“使用 `$arena-pcg-draft` 生成关卡初稿”。项目根目录的 [AGENTS.md](../../AGENTS.md) 指向共享 [skill](../../.agents/skills/arena-pcg-draft/SKILL.md)，无需携带旧聊天记录。需要可用的 Unity Pipeline 连接才能取得当前 Context 和真实校验报告。

完成基础试玩后的候选路线见 [玩法扩展与 ECS 学习建议](Docs/玩法扩展与ECS学习建议.md)。该文档是可调整的讨论记录，后续内容和顺序由项目作者决定。

建议按这个顺序阅读，先改一条规则再运行：

1. `Runtime/ArenaComponents.cs`：实体上保存什么数据。Enemy 是标签，Health 是数据，PlayerCircle 是输入状态。
2. `Runtime/CircleDamageSystem.cs`：最小的一条完整 ECS 规则，中心距离的平方与半径平方比较，然后扣除 DPS × DeltaTime。
3. `Runtime/WaveSpawnSystem.cs` 与 `Runtime/ArenaSimulation.cs`：计时、创建实体、保存随机状态、四边等概率采样。
4. `Runtime/ArenaBootstrap.cs` / `ArenaPointer.cs`：场景入口、鼠标射线与地面相交、写入组件、重开清理。
5. `Runtime/ArenaView.cs` / `ArenaHud.cs`：读取 ECS 数据后显示，不决定移动、伤害或胜负。

运行顺序由系统的 UpdateAfter / UpdateBefore 声明：

刷怪 → 移动 → 圆圈伤害 → 清理死亡 → 攻击基地 → 胜负判定。

怪物没有 MonoBehaviour 玩法逻辑。Entity 中的 LocalTransform 是位置来源，GameObject 胶囊只是同步外观。
默认关卡共 50 只，直接遍历和少量 GameObject 足够。没有引入 Jobs、复杂索引、Entities Graphics 或通用框架。

## PCG 边界

### 手动试玩候选关卡

在编辑模式打开 **Arena Demo > PCG > 手动试玩候选关卡**，选择候选 JSON。可以用[有限修复通过的三波样本](../../Pcg/RepairRuns/b415df1025db454dac838587982d6529/attempt-02/candidate.json)。编辑器读取文件快照，在 ArenaDemo 场景用当前怪物表、场地参数和场景默认种子开局。工作台步骤③静态通过且指纹匹配时，也可点击「手动进局试玩」，输入复检通过后使用工作台快照和 Context 种子；种子为 0 时 Runtime 使用 1。两种入口均使用 ArenaDemo 场景绑定配置。

移动鼠标控制圆圈。用这个样本观察刷怪时，可以把圆圈放在基地中央。按 R 或点「重新开始」会重新运行同一份候选，文件改动后重新从菜单选择即可载入新版。停止播放后，可通过 **Arena Demo > Open Playable Scene** 和普通 Play 进入正式关卡。

样本的三波预期分别是第 5 秒普通怪 10 只，第 20 秒普通怪 21 只、快速怪 3 只，第 35 秒普通怪 30 只、快速怪 20 只。PlayMode 测试 `ArchivedCandidateSpawnsByTypeAndTimeAndSurvivesRestart` 在各波出现的帧查询新 Entity 的 EnemyType，核对种类、数量和对局时间。逐波记录位于 `Logs/ArenaValidation/candidate-play-evidence.txt`。

2026-11-22 首次实测使用默认种子 20260918、基地血量 200、圆圈守在中央，以 3 倍速运行。三波在对局时间 5.0977、20.0502、35.0023 秒首次被观察到，类型与数量均符合预期。第三波出现时累计生成 84 只，已消灭 29 只。候选的 R 键重开、普通入口的两波对局，以及 130 项 EditMode 和 2 项 PlayMode 测试均通过。

### 仅核对刷怪波次

在编辑模式打开 **Arena Demo > PCG > 候选自动运行观察**，选择「仅核对刷怪波次」，选取本地候选 JSON 并填写正整数种子，点击「开始验证」。Unity 会进入 ArenaDemo 场景，以该种子开局，自动把圆圈放在基地中央。全部波次核对结束后退出播放，窗口显示波次摘要，可点击「刷新结果」或展开原始报告 JSON。手动操作关卡请使用上面的「手动试玩候选关卡」。

预期来自输入 JSON。每波的计划时间是各波等待秒数的累计值，预期数量按怪物 ID 汇总。实际值在刷怪系统完成每一波时采集，此时新生实体还没移动或受伤。报告中的 `waveIndex` 从 0 开始，`actualTime` 是对局秒数，允许一帧的时间差。`observed` 为 false 表示这一波还没有观测值。

AI 可以用 `pcg_start_wave_check(candidateJson, seed)` 开始，等 Unity 切换播放模式后用 `pcg_get_wave_check(runId)` 读取进展。记录在项目根目录 `Pcg/PlayRuns/<runId>/`。当状态为 `passed`，报告中每波的时间和怪物组合均已核对。若基地提前失守，结果为 `incomplete`，尚未出现的波次仍待验证。该检查衡量刷怪执行情况，难度评分另行评估。

第一次手动操作可以选[四波候选](../../Pcg/ValidationRuns/8a02fa25947f4a958131ef240a57b3ba/candidate.json)，种子填 `71`。第四波计划在对局第 50 秒生成，包含 42 只普通怪和 6 只快速怪。打开新报告的 `waves[3]`，对照 `expected` 和 `actual` 两列。之前的[四波实机报告](../../Pcg/PlayRuns/20261123T090540978-2c0a1cc8/report.json)可作参考。

### 跑完整局观察胜负

在 Unity 编辑器**顶部主菜单**打开 **Arena Demo > PCG > 候选自动运行观察**，选择「跑完整局观察胜负」。选择上面的四波候选，种子仍填 `71`，点击「开始整局观察」。也可从工作台步骤③点击「送入自动运行观察」，输入复检通过后预填快照及 Context 种子，默认选中整局模式，等用户确认后手动开始。种子为 0 时须填写正整数；需要更换来源时点击「改用本地 JSON 文件」。最后一波出现后继续看，直到基地被摧毁或场上怪物全部被消灭。Unity 自动退出播放后查看战报摘要（波次状态、胜负、耗时、基地血量、出生、击杀、剩余），可刷新或展开原始报告 JSON。AI 可调用 `pcg_start_match_observation(candidateJson, seed)`，再通过与波次验证相同的 `pcg_get_wave_check(runId)` 取回报告。

读报告时可以依次回答三个问题。

1. `status` 说明工具进行到了哪里。整局取得胜负时为 `completed`。
2. `waveStatus` 跟踪关卡配置中各波敌人的生成。技能召唤的敌人不参与逐波核对。最后一波按配置出现时即可为 `passed`，此时对局可能还在进行。如果基地在后续波次出现前失守，剩余波次缺少实测，值为 `incomplete`。
3. `match.observed` 为真时，`match.outcome` 是该次实际胜负。`baseHealth` / `baseMaxHealth` 是终局基地血量，`elapsedSeconds` 是对局秒数。`spawned` 累计已生成的波次敌人。`killed` 和 `remaining` 分别统计累计击杀和终局存活的敌人，均包含技能召唤产生的敌人。当前策略 `center-hold-v1` 全程把攻击圆放在基地中央。对比结果时还可以查看同目录 `request.json` 中的种子、Unity 版本、玩法程序集标识和怪物表指纹。

**连着读两步代码时**，先在 [CandidateWaveWindow.cs](Editor/Pcg/CandidateWaveWindow.cs) 找 `MenuItem`、`OpenSnapshot()` 和 `StartRun()`，看同一个窗口如何把工作台快照或所选文件、种子传到对应模式入口。再到 [CandidateWaveRun.cs](Editor/Pcg/CandidateWaveRun.cs) 找 `OnWaveSpawned`，沿 `Observe()` 去看[预期和实测如何对照](Editor/Pcg/CandidateWaveVerifier.cs)，最后回到 `CandidateWaveRun.Update()` 和 `CompleteMatch()` 看谁决定结束观察。Test Runner 里的 `ArchivedCandidateSpawnsByTypeAndTimeAndSurvivesRestart` 写死三波归档样本，方便发现今后改坏了原有行为。日常换候选从顶部主菜单进入。

同一份四波候选和种子 `71` 有两份可直接打开的记录。[波次报告](../../Pcg/PlayRuns/20261124T075556382-dbc742cb/report.json)在第 50.02 秒记录了最后一波。[整局报告](../../Pcg/PlayRuns/20261124T075416734-3edf7c74/report.json)记录了第 66.35 秒基地失守，当时累计出生 118 只、击杀 116 只、存活 2 只。另一个专门构造的[五波快速怪样本](../../Pcg/PlayRuns/20261124T075707655-7932026d/report.json)在第三波后失守，可对照最后两波的 `observed=false`。

想看胜局时，从同一窗口选择[两波普通怪候选](../../Pcg/PlayRuns/20261124T075758761-083fde8f/candidate.json)，种子填 `71`。这次观察在第 35.51 秒结束，30 只全部被消灭，基地剩余 148.26 / 200。[胜局报告](../../Pcg/PlayRuns/20261124T075758761-083fde8f/report.json)

### 从需求跑到整局报告

从 [PCG 学习演示](../../Pcg/Demos/README.md) 打开完整案例。演示包含自然语言需求、模型初稿、静态校验、有限修复、重复候选停止和 Unity 终局报告。新对话的调用方式和复现步骤也收在这里。

### 出生位置

运行时只生成出生位置，不随机改变所加载关卡的波次数量或时间。编辑器外的 AI 工作流可以生成另一份候选 JSON，但不会自动替换正式关卡。
每次开局用配置种子初始化随机状态；生成一波后把状态存回 GameState，下一波继续这个序列。
相同配置和种子重现两波全部 50 个出生点。重开不会重新抽取种子。
生成点位于四条边上；随后同帧移动系统可能已让怪物向内移动一小步，因此截图中的中心不必仍精确在边界上。

## PCG 候选静态校验验证（2026-10-31）

75 项 EditMode、1 项真实场景 PlayMode 回归通过。菜单与 Pipeline 均完成错误候选到修正候选的校验，结构化报告与输入快照一致。此结果验证静态工具和现有试玩，尚未实现任意候选的自动实机评估。详见 [本轮验收记录](Docs/PCG候选静态校验.md)。

## 关卡 JSON 迁移验证（2026-10-31）

43 项 EditMode 测试、50 项生命周期检查和真实场景 PlayMode 通过。默认波次在约 5 秒、20 秒生成，获胜、失败和重开正常；怪物数据与固定种子下的生成顺序保持一致。导表与 PCG 上下文工具通过验证。完整范围、结果与证据位置见 [关卡 JSON 迁移记录](Docs/关卡JSON迁移计划.md)。

## 迁移前历史验证（2026-10-22）

多怪物与配置接入后，19 项 EditMode 测试、49 项生命周期检查和真实场景 PlayMode 均通过。第一波 5.0029 秒，第二波 20.0050 秒；守住基地获胜、不攻击失败、R 与 HUD 重开均通过。1080p 截图中场地完整、两种怪物可区分。详见 [本次验证与数据流](Docs/怪物配置与ECS数据流.md)。

## 初版验证记录（2026-09-18，数值结果为历史记录）

- EditMode：8 项真实 ECS World 测试，通过。包含 5/20 秒与 10/40 数量、第一波存活时第二波生成、两波 50 个边缘点及种子复现、四边采样、圆心边界、DPS × 时间、移动停止距离、基地攻击、死亡顺序、胜负与重开隔离。
- PlayMode：加载实际试玩场景，通过 Input System 注入鼠标和 R 键，跑通获胜、失败、重开和怪物外观清理。没有直接修改怪物血量或胜负来制造通过结果。
- 自动试玩使用 3 倍游戏时间以缩短测试；退出测试恢复原时间倍率。正常 Play 为 1 倍。测试记录中的秒数均为对局游戏时间。
- 一次实际记录：第一波 5.002 秒；第二波 20.005 秒（第一波还剩 2 只）；37.162 秒消灭 50 只并获胜，基地剩余约 111；不攻击在 24.902 秒失败。
- 1920×1080 实际截图检查：场地完整、两侧界面不挡场地、圆圈与基地可见，胜利/失败状态可读。
- 普通 Play 额外核验时间倍率为 1，并向 Game 视图发送真实鼠标按下/松开事件点击“重新开始”：从失败恢复至 Playing，基地血量恢复 200，计时与波次重新开始。

证据保存在项目 `Logs/ArenaValidation/`：EditMode / PlayMode JSON、`play-evidence.txt` 与波次/胜利/失败/重开 PNG。
重新运行：**Window > General > Test Runner**，分别在 EditMode / PlayMode 运行 `ArenaDemo.Tests`。

这是一段用于学习和验证规则的试玩，尚未做策略平衡。当前数值下把圆圈守在基地附近可以获胜；塔防建造、肉鸽选择、程序生成波次组合都留待后续。

`Editor/ArenaSceneSetup.cs` 是一次性创建场景与资源的小工具；场景已经保存，运行游戏不会重新生成或覆盖它。
开始本次工作时未命名的原场景已另存为 `Assets/Scenes/BeforeArenaDemo.unity`，原有 SampleScene 也保留。
