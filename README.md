# ArenaDemo（圆域 · 守卫基地）

> 基于 **Unity 6 (`6000.6.1f1`) + Entities (`6.6.0`)** 的 Gameplay 规则架构与受约束 AI 关卡生成实验项目。  
> 本仓库采用极简灰盒表现，专注于验证三件事：**ECS 帧内确定性系统边界**、**共享行为树与实体状态分离的玩家反制机制**，以及**受 C# 强约束校验与实机核验保护的 AI 波次配置工作流**。

**技术栈**：`Unity 6000.6.1f1` · `Unity DOTS / Entities 6.6.0` · `C#` · `Luban` · `NUnit (EditMode & PlayMode)` · `Unity MCP`

![ArenaDemo 对局概览](docs/images/arena-match-overview.png)

---

## 一、项目解决什么问题

在商业手游的关卡生产调研中，非网格化 3D 物理场景的生成结果往往伴随极高的人工试玩验证成本；相比之下，**守点波次配置**具备客观、可程序化验收的规则边界。本项目围绕这一场景搭建了完整的玩法运行时与 AI 辅助配置闭环：

1. **ECS 确定性战斗规则**：所有玩法状态保存在 ECS 组件与 `DynamicBuffer` 中，`GameObject` 仅负责同步外观与 HUD 显示；通过显式系统更新顺序锁死同帧击杀、召唤与受击边界，配合接管 `RandomState` 实现固定种子下的出生序列完全可复现。
2. **可反制的敌人行为树决策**：在普通怪与快速怪的数值差异之外，引入需要玩家主动抉择的**召唤师（ID `1003`）**——玩家必须在“守在基地清眼前杂兵”与“移动伤害圈覆盖打断远处召唤师读条”之间做取舍。
3. **防幻觉的 AI 波次生产闭环**：拒绝裸调大模型直接替换正式配置，通过 **结构化硬约束（Intent）+ Unity 实时目录上下文（Context）+ 独立 C# 校验器 + 至多 2 轮有界修复 + Unity 运行核验**，将模型输出约束在可验证、可追溯的工程护栏内。

---

## 二、ECS 战斗管线与召唤师反制机制

### 1. 帧内系统更新顺序（`ArenaSimulationGroup`）

```mermaid
flowchart LR
    A["WaveSpawnSystem<br/>按时间与种子刷计划波次"] --> B["BehaviorTreeSystem<br/>眩晕 → 施法 → 攻击 → 移动"]
    B --> C["EnemyMoveSystem<br/>推进移动态敌人"]
    C --> D["CircleDamageSystem<br/>玩家圆圈范围扣血"]
    D --> E["EnemyDeathSystem<br/>清理归零实体并记击杀"]
    E --> F["SummonSpawnSystem<br/>为存活施法者生成召唤物"]
    F --> G["BaseAttackSystem<br/>射程内存活敌人扣基地血"]
    G --> H["MatchOutcomeSystem<br/>计划波次结束且场上清零判胜"]
```

核心确定性不变量：
- **当帧死亡不伤基地**：`EnemyDeathSystem` 严格先于 `BaseAttackSystem` 执行，本帧被伤害圈击杀的敌人不会继续结算对基地的攻击。
- **死亡施法者不出怪**：`BehaviorTreeSystem` 读条完成时仅在组件上标记 `SpawnPending`；待 `EnemyDeathSystem` 清理完当帧死亡单位后，`SummonSpawnSystem` 仅为**仍存活**的召唤师实际生成小怪。
- **同帧冲突打断优先**：召唤师读条期间被伤害圈连续覆盖满 `0.3s` 即触发打断并进入 `4s` 眩晕（中途移开则覆盖计时归零）；若读条完成与打断阈值在同一帧同时满足，优先判定打断。
- **单树共享与实体状态隔离**：每个 ECS `World` 仅构建一棵共享节点树（`PrioritySelector`），冷却、读条、连续覆盖时长与阶段均存储在各实体独立的 `SummonState` 组件中，多只召唤师同场并发施法互不串扰。
- **计划波次与召唤物计数分离**：技能召出的普通怪挂载 `Summoned` 标签，正常参与移动、攻击基地、被击杀与阻止提前判胜，但**不计入关卡计划波次刷怪核对**（例如“计划出生 3 只、累计击杀 5 只后获胜”为合法预期结果）。

### 2. 召唤师读条与打断实机对照

| 召唤师读条预警（橙色进度条，读满召出 2 只普通怪） | 玩家持续覆盖 `0.3s` 打断施法（转入蓝色眩晕停滞 `4s`） |
| :---: | :---: |
| ![召唤师施法读条](docs/images/summoner-casting.png) | ![召唤师被打断眩晕](docs/images/summoner-stunned.png) |

---

## 三、受程序约束的 AI 波次生成与核验工作流

工作流严格区分三个不同层级的结论：**「模型写出了合法 JSON」 ≠ 「配置满足策划原始约束」 ≠ 「Unity 实际刷怪无误且当前策略能赢」**。

```mermaid
flowchart TD
    Req["自然语言关卡需求<br/>例：四波，第三波起零星快速怪"] --> Ctx["从 Unity 提取真实 Context<br/>怪物目录 / 场景规则 / contentHash"]
    Req --> Intent["拆解结构化 Intent v2<br/>按波数量、占比上限、跨波递增硬约束 + 节奏偏好"]
    Ctx --> Gen["AI 会话生成候选 JSON 与设计说明"]
    Intent --> Gen
    Gen --> Val["C# 独立静态校验 CandidateValidationService<br/>结构合法性 + 目录 ID 引用 + 原始 Intent 逐项核对"]
    Val -- "校验失败（返回错误码与 JSON 路径）" --> Guard{"有界修复状态机<br/>RepairRunService"}
    Guard -- "未超 2 轮且非重复候选" --> Fix["AI 按错误报告定向修复<br/>锁定原 Intent/Context 复检"]
    Fix --> Val
    Guard -- "重复候选 / 耗尽 2 轮预算 / 输入阻塞" --> Stop["提前终止并归档原因<br/>stopped（如 repeated_candidate）"]
    Val -- "静态校验通过（绑定 candidateHash）" --> Play["经 Unity MCP 启动实机整局观察<br/>固定种子 + center-hold-v1 策略"]
    Play --> Report["归档 PlayRun 报告<br/>逐波核对实际刷怪类型/数量/时刻 + 终局胜负与基地血量"]
```

关键工程护栏：
- **防篡改复检**：进入有限修复（`RepairRunService`）后，复检强制锁定初始 `Intent` 与 `Context` 快照，防止修复过程中通过放宽原始需求来“绕过”报错。
- **防拆组绕过占比（NUnit 边界覆盖）**：同一波若将同种怪物拆成多个刷怪组（如上限 `40%` 时拆为 `6 + 7` 两组规避单组检查），`IntentValidation` 会先按整波同类怪物汇总再判定占比，由 `IntentValidationTests` 专项覆盖。
- **候选与正式资源隔离**：所有生成初稿、校验快照、修复轨迹与运行战报均归档于项目根 `Pcg/` 目录，不会自动覆盖 `Assets/ArenaDemo/Resources/ArenaLevels/` 下的正式关卡。

---

## 四、可直接复核的仓库运行样本

以下样本与原始 JSON 报告均保存在仓库 `Pcg/` 目录下（默认测试种子 `20260918`，中心守点策略 `center-hold-v1`）：

| 验证场景 | 核验结果摘要 | 仓库内可核查证据 |
| :--- | :--- | :--- |
| **三分支完整闭环演示**<br>（直通 / 越界修复 / 重复止损） | ① 初稿直通并在 `51.95s` 获胜；<br>② 第三波 `14/33` 快速怪触发 `INTENT_MONSTER_SHARE`，1 轮定向修复后通过并获胜（基地剩 `84.03/200`）；<br>③ 注入非法字段 `baseHealth` 并原样重提，触发 `stopped / repeated_candidate` 提前止损。 | [完整演示说明与索引](Pcg/Demos/2026-11-24-wave-workflow/README.md) |
| **四波需求端到端实机**<br>（第三波起零星快速怪） | 四波“普通+快速”依次为 `10+0`、`22+0`、`30+2`、`39+3`，计划时刻 `5/20/35/50s` 全部核对通过；`66.81s` 获胜，消灭 `106/106`，基地剩 `9.75/200`。 | [run.json](Pcg/Drafts/2026-11-26-four-waves-live-d37b1050/run.json) |
| **新会话 MCP 全链路计时样本** | 独立新会话从读取工作区、取真实 Context、生成校验到实机整局归档全流程自动跑通；三波核对通过，`51.95s` 获胜（消灭 `66/66`，基地剩 `81.71/200`）。 | [timing.md](Pcg/Drafts/2026-11-27-three-waves-c0bb7c77/timing.md) |
| **刷怪配置正确但策略失守**<br>（区分“配表合规”与“能打赢”） | 五波静态校验与实机刷怪核对均通过；但在中心固定策略下第 `70.99s` 基地失守（出生 `150`、击杀 `106`、剩余 `44`），直观区分刷怪执行指标与策略胜率指标。 | [report.json](Pcg/PlayRuns/20261126T164900105-135f3922/report.json) |
| **召唤师打断与混波样本** | 提供单召唤师读条/打断手写测试关与含召唤师的双波混合样本，验证施法打断、眩晕停滞及召唤物与计划波次计数隔离。 | [打断样本](Pcg/Examples/summon-interrupt-playtest.json) · [混波样本](Pcg/Examples/summon-mixed-wave-playtest.json) · [波次核对报告](Pcg/PlayRuns/20261208T081440987-8b67e966/report.json) |

---

## 五、快速运行指南

1. **环境要求**：使用 **Unity `6000.6.1f1`** 打开项目根目录。
2. **游玩默认守点关卡**：
   - 打开场景 `Assets/ArenaDemo/Scenes/ArenaDemo.unity`（或顶部菜单 **Arena Demo > Open Playable Scene**），Game 视图切至 `1920x1080` 后点击 **Play**。
   - 移动鼠标即可控制绿色持续伤害圈（无需按键），按 **`R`** 或点击右侧按钮按原种子重开。
3. **体验召唤师读条与打断反制**：
   - 顶部菜单打开 **Arena Demo > PCG > 手动试玩候选关卡**，选择 `Pcg/Examples/summon-interrupt-playtest.json`。
   - **观察召唤**：开局第 `2s` 刷出紫色召唤师，将圆圈移开等待橙色读条走满，其两侧会召出 2 只普通怪。
   - **观察打断**：按 `R` 重开，待橙色读条出现后将伤害圈覆盖在召唤师身上约 `0.3s`，读条即被打断并转为蓝色眩晕状态原地停滞 `4s`。
4. **使用 PCG 校验与整局观察工具**：
   - 顶部菜单 **Arena Demo > PCG** 下有三个入口：**关卡生成与静态校验**（开窗自动获取 Context，可按需重新获取 → Intent 与生成 Prompt → 候选静态校验 → 步骤④有限修复，最多两轮，可退出关联）、**候选自动运行观察**（仅核对刷怪波次或跑完整局观察胜负）、**手动试玩候选关卡**（选择本地 JSON 直接试玩）。工作台静态通过并复检输入后可传递候选快照；自动观察预填种子，需手动点击开始。菜单与 MCP 命令共用底层 C# 服务。
5. **运行自动化测试**：
   - 打开 **Window > General > Test Runner**，可分别运行 `EditMode`（ECS 确定性规则、怪物导表、Intent 边界与有界修复状态机）与 `PlayMode`（真实场景胜负、重开清理与归档候选刷怪核对）测试集。

---

## 六、核心代码导航与当前边界

### 代码阅读路径

- **ECS 战斗核心与数据流**
  - [ArenaComponents.cs](Assets/ArenaDemo/Runtime/ArenaComponents.cs) / [SummonComponents.cs](Assets/ArenaDemo/Runtime/SummonComponents.cs)：全部纯数据组件、波次切片缓冲与召唤师状态定义。
  - [ArenaSimulation.cs](Assets/ArenaDemo/Runtime/ArenaSimulation.cs) / [ArenaContent.cs](Assets/ArenaDemo/Runtime/ArenaContent.cs)：对局实体构建、Luban 怪物定义到连续缓冲索引映射、确定性边缘采样。
  - [BehaviorTreeSystem.cs](Assets/ArenaDemo/Runtime/BehaviorTreeSystem.cs) / [SummonSpawnSystem.cs](Assets/ArenaDemo/Runtime/SummonSpawnSystem.cs)：单树共享优先级重评、同帧打断判定与死亡清理后延迟生成召唤物。
  - [WaveSpawnSystem.cs](Assets/ArenaDemo/Runtime/WaveSpawnSystem.cs) / [CircleDamageSystem.cs](Assets/ArenaDemo/Runtime/CircleDamageSystem.cs) / [EnemyDeathSystem.cs](Assets/ArenaDemo/Runtime/EnemyDeathSystem.cs) / [BaseAttackSystem.cs](Assets/ArenaDemo/Runtime/BaseAttackSystem.cs) / [MatchOutcomeSystem.cs](Assets/ArenaDemo/Runtime/MatchOutcomeSystem.cs)：局内规则流水线。
- **AI-PCG 校验、有限修复与实机观测**
  - [PcgCommands.cs](Assets/ArenaDemo/Editor/Pcg/PcgCommands.cs)：暴露给 Unity CLI / MCP 的统一命令入口。
  - [GenerationContextService.cs](Assets/ArenaDemo/Editor/Pcg/GenerationContextService.cs) / [CandidateValidationService.cs](Assets/ArenaDemo/Editor/Pcg/CandidateValidationService.cs) / [IntentValidation.cs](Assets/ArenaDemo/Editor/Pcg/IntentValidation.cs)：真实上下文提取与结构/业务硬约束校验。
  - [RepairRunService.cs](Assets/ArenaDemo/Editor/Pcg/RepairRunService.cs)：最多 2 轮有界修复、重复候选拦截与轨迹持久化。
  - [CandidateWaveRun.cs](Assets/ArenaDemo/Editor/Pcg/CandidateWaveRun.cs) / [CandidateWaveVerifier.cs](Assets/ArenaDemo/Editor/Pcg/CandidateWaveVerifier.cs)：Play Mode 逐波刷怪核对与整局胜负观测。
  - [SKILL.md](.agents/skills/arena-pcg-draft/SKILL.md)：驱动外部 Agent 执行需求澄清、生成、修复与实机核验的工作流规范。
- **自动化回归测试与更细文档**
  - [ArenaSimulationTests.cs](Assets/ArenaDemo/Tests/Editor/ArenaSimulationTests.cs) / [IntentValidationTests.cs](Assets/ArenaDemo/Tests/Editor/IntentValidationTests.cs) / [RepairRunTests.cs](Assets/ArenaDemo/Tests/Editor/RepairRunTests.cs) / [ArenaPlayTests.cs](Assets/ArenaDemo/Tests/PlayMode/ArenaPlayTests.cs)
  - 详细操作与阶段演进记录见 [Assets/ArenaDemo/README.md](Assets/ArenaDemo/README.md)。

### 当前工程边界说明

- 当前场景规模为数十至百余单位的规则验证实验场，专注于数据归属、更新顺序与工具链闭环，暂未引入 `IJobEntity` / `Burst` 多线程并行或 `Entities Graphics` 海量渲染优化。
- PCG 实机核验当前采用固定策略 `center-hold-v1` 衡量确定性基准表现，尚未接入拟人走位 AI 或自动难度主观评分器；召唤师（`1003`）当前用于行为树反制与手写/波次核对验证。
