---
name: arena-pcg-draft
description: 为 ArenaDemo 生成和验证候选关卡。普通生成请求默认从需求澄清、静态校验走到 Unity 整局观测和报告归档，也支持单独检查、有限修复或核对刷怪。
---

# Arena PCG 关卡生成与验证

当前 AI 会话担任协调与生成者；这份 skill 是操作说明，不是独立后台服务。
支持在同一次会话中依次完成需求澄清、Intent、Context、生成初稿、静态检查、获授权的有限修复、整局观测和归档。另支持获授权的单次修复，以及由会话协调、C#计数与归档的最多两次修复。编辑器支持手动试玩和传入候选与种子的逐波实机验证，另可在固定操作策略下观察整局胜负与基地血量，指定三波样本另有固定回归。自动难度评估仍待开发。
用户只要求讨论时，只分析与澄清，不落盘、不执行生成和校验。

## 先读资料与发现入口

所有项目路径均相对项目根解析。本文件到项目根为三级：
- [维护说明](../../../Assets/ArenaDemo/Docs/Intent到配置初稿.md)：操作、v2 字段及状态语义。
- [Intent v2 示例](../../../Pcg/Examples/three-wave-intent.json)：参考结构，不照搬示例需求或数字。
- [静态检查说明](../../../Assets/ArenaDemo/Docs/PCG候选静态校验.md)：检查边界与快照。
格式或行为有疑问时读 `Assets/ArenaDemo/Editor/Pcg/` 当前代码；怪物目录、数量范围、等待时间和指纹从真实 Context 获取，不在本 skill 固化。

优先发现当前 MCP 可用工具及其 schema：`pcg_get_generation_context`、`pcg_prepare_generation`、`pcg_validate_candidate`、`pcg_prepare_repair`、`pcg_start_repair_run`、`pcg_submit_repair`、`pcg_get_repair_run`、`pcg_start_wave_check`、`pcg_start_match_observation`、`pcg_get_wave_check`。
CLI 可先 `Get-Command unity -ErrorAction SilentlyContinue`，或检查本机候选 `$env:LOCALAPPDATA\Unity\bin\unity.exe`；不要写死账号目录或端口。
使用实际可用的可执行文件：
```powershell
& $unityExe pipeline editors --json
& $unityExe command --query pcg --json --project-path $projectRoot
```
`pipeline editors` 用于发现编辑器，无需 `--project-path`；核对它返回的项目，再按发现的命令 schema 调用，其他项目命令的 `--project-path` 指向当前工作区。
MCP 和 CLI 都无法连接时，记录阻塞阶段和原因；离线验算只能列作辅助信息。手动工作台菜单为 **Arena Demo > PCG > 关卡生成与静态校验**，使用剪贴板协作模式。步骤①开窗时若无关联运行且 Context 为空，自动获取当前 Context，空白 Intent 补模板。在「上下文参数与原始 JSON」折页调参后旧上下文和报告失效，点击「重新获取上下文」；步骤②填写需求与 Intent，检查约束并复制 AI 生成 Prompt；步骤③粘贴或导入候选并校验、另存，独立显示 scope=static 状态和违规；步骤④拒绝时可开始最多两轮返修，ready 时锁定原始输入，独立返修候选框提交后同步步骤③。不编造上下文或通过结果。

## 从需求跑到整局报告

“生成一个关卡”“帮我做四波”等普通生成请求默认交付候选和整局实机报告。静态通过后直接启动整局、轮询并归档，用户无需另提“实机”。用户明确说“只要初稿”“只做静态检查”“不要进 Play Mode”时才将生成交付限于初稿或静态结果；单独校验已有候选、仅核对刷怪、仅讨论等请求按指定范围执行。有限修复沿用用户授权；静态拒绝且未获修复授权时，说明问题并询问是否修复。未指定种子时使用真实 Context 的默认种子并记录。整局观察已经核对波次，因此同一份候选只需启动整局入口。

1. 选择一个唯一运行目录。普通任务放在 `Pcg/Drafts/`，学习演示放在 `Pcg/Demos/`。保存需求、Intent、Context、生成任务和候选。在 `run.json` 记录当前阶段、种子、候选指纹、各工具返回的状态和 ID。修复入口返回 repairRunId，实机入口另返回 playRunId。获得 ID 后即记录，跨阶段按 candidateHash 对照。
2. 生成初稿后提交静态检查。passed 后按本轮范围进入第 3 步（普通生成默认整局）。CLI 可能在返回有效 rejected 报告时以非零退出，用本次 validationId 和归档核实。rejected 且已授权有限修复时，以原需求、Intent、Context 和失败候选开始修复。后续提交使用同一 repairRunId 和工具规定的提交字段。修复通过后读取通过的 attempt 中的候选原文。blocked、error 或 stopped 时保留实际原因并停止。
3. 读取待执行的准确候选文本，核对它对应静态通过报告。用 `pcg_start_match_observation` 开始并保存 runId，用 `pcg_get_wave_check` 查询至终态。保持同一 runId，短暂断连时有限重连并读取同一记录。两个阶段的 `candidateHash` 应一致，发现不一致则记下错误并停止关联。
4. 保存最终结果与原始档案路径。整体 completed、waveStatus passed、且已观测胜负时，完整实机取证阶段结束。败局照实记录。提前失守的 incomplete 波次、mismatch、异常或超时均保留已取得的证据和停止原因。修复预算用于纠正候选的静态问题，实机表现或运行故障交给用户决定后续目标。

换对话或中断时，先读 `run.json` 和已有 ID。已有修复或实机运行就先查该运行。工具调用结果不明时，检查目录及输入指纹，确认是否已落盘再决定下一步。复现现有实机证据时使用保存的候选、种子、策略和环境信息。演示入口见 [PCG 学习演示](../../../Pcg/Demos/README.md)。


## 需求与输入

先调用上下文入口取得本次真实 `liveContext`，再针对影响设计的缺口集中追问一两项；固定规则不用问用户。
保留用户原话，区分三层：原始需求；可表达且必须满足的硬约束；`preferences` 软指导。
用户已明确的选择无需重问；已授权自由选择的细节在合法范围内补齐并解释。模板默认不代表用户确认。
遇到歧义、冲突或当前不支持的硬要求，说明缺口并等用户决定；不得降为软偏好、改写要求或修改 Context 绕过校验。

根据用户要求和真实 Context 整理 v2 Intent，参考维护文档与示例的完整字段；不把示例当默认关卡。
`preferences` 不能替代程序可表达的硬约束，也不代表已被静态验收。未支持的新语义需要另行讨论代码能力。
执行获授权的初稿任务时，在所选运行目录保存原始需求、Intent、完整 Context；目录使用时间加随机标识，避免覆盖旧记录。
准备请求包含 `userRequest`、`intentJson`、`contextJson`；后两者是 JSON 文本字符串，不是展开后的对象。
PowerShell 通过变量及 `ConvertTo-Json` 构造嵌套请求，按发现的 schema 传入，避免手拼引号转义：
```powershell
$prepareRequest = @{
  userRequest = $userRequest
  intentJson = $intentJson
  contextJson = $contextJson
} | ConvertTo-Json -Depth 20 -Compress
```
保存实际准备请求和返回任务，调用 `pcg_prepare_generation`。输入报告 `scope=inputs` 的 `passed`、任务 `ready` 仅表示输入可用于生成，不等于候选通过。

## 生成、检查与交付

读取实际返回的 `generationPrompt` 后生成独立候选 JSON，另写设计说明：哪些来自用户，哪些数值由生成者选择，哪些偏好只能初步解释。
候选格式以任务和当前代码为准，不把说明、Intent 或报告混入候选。
保存实际候选与说明，再调用 `pcg_validate_candidate`，请求含 `candidateJson`、原始 `intentJson`、原始 `contextJson` 三个 JSON 文本字符串；同样用变量序列化。
把返回报告保存在本次运行目录。工具另在 `Pcg/ValidationRuns/<validationId>/` 归档校验输入与报告；保留路径和返回证据。

按本阶段实际状态处理：
- `blocked`：先报告 Intent/Context 的问题；若资料 stale，重新取得 Context，保留原始需求并重核 Intent。需要用户决定时停等。
- `error`：报告工具或目录故障，不把它说成候选设计失败。
- `rejected`：记录候选问题。已授权修复时进入对应流程，其余情况交付报告并停止。
- `passed`：记录候选、设计说明、输入与报告路径、validationId 和指纹。普通生成直接进入整局观测；仅静态任务在此交付。

普通生成的完成依据是同一候选的 `playRunId` 和归档终态报告。只有静态报告时继续执行；实机受阻则报告已完成阶段、阻塞原因和未取得的结果。
按本轮已获授权的范围继续修复或实机；提交、推送或切换正式关卡需要用户另外授权。

## 单次修复（用户已要求修复时）

先读[单次修复说明](../../../Assets/ArenaDemo/Docs/从错误报告到单次修复.md)。当前只处理一次，不擅自开启循环。通过 MCP/CLI 调用 `pcg_prepare_repair` 准备单次修复。
使用原始用户需求、失败候选、原始 Intent 和 Context 调用 `pcg_prepare_repair`，请求字段为 `userRequest`、`candidateJson`、`intentJson`、`contextJson`（后三者是 JSON 文本）。不要传旧报告；工具会重新校验。
- `ready`：报告仍为 rejected，表示可交给 AI 修复，不代表修复通过。
- `passed`：无需修复；`blocked`：先解决输入；`error`：先解决工具。后三种均无修复提示，不能拿剪贴板旧任务继续。
读取实际 `repairPrompt`，只修改候选，保留用户要求和原始 Intent/Context，不改规则、代码或正式资源来绕过错误。约束无解或语义冲突时停下来说明。
在本次运行目录的 `repair-01/` 保存请求、返回任务、新候选和单独的改动说明，保留旧候选；调用 `pcg_validate_candidate` 使用同一 Intent/Context 验收，保存实际报告。准备工具不落盘，需要会话保存；校验工具另存 ValidationRuns。
一次提交后结束单次修复。普通生成中的修复通过后继续整局观察，单独请求一次修复时交付该次结果。用户要求有限循环时使用下节入口。

## 有限修复（用户要求修复循环时）

先读[有限修复说明](../../../Assets/ArenaDemo/Docs/有限修复的记录与停止.md)。当前会话协调模型；C#负责记录、校验、预算和停止决策。手动工作台步骤④仅提供有限修复。点击「开始有限修复」，复制当前返修 Prompt，使用独立候选框与修改说明提交。「历史返修记录」可加载或刷新记录，ready 时只能刷新当前记录。ready 和终态均可「退出当前返修」，保留归档和次数，可按原 runId 恢复。
用用户原话及三份原始JSON调用 `pcg_start_repair_run`，保存返回runId。工具自动在 `Pcg/RepairRuns/<runId>/` 归档，初稿为attempt-00，不消耗修复次数。中断或换对话时先用 `pcg_get_repair_run` 读取同一记录，不重新start重置预算。读取状态本身不会重新校验环境。
仅当返回status=ready且nextTask存在时，读取实际nextTask.repairPrompt生成一次候选和修改说明。调用 `pcg_submit_repair`，request包含runId、expectedAttempt（当前attemptsUsed+1）、candidateJson（完整JSON文本）、changeSummary。工具使用锁定的原始Intent/Context重新校验并存档；循环验收不要绕去独立校验入口，否则运行次数不会推进。
- ready：还有机会，依据新的任务继续；不能假定错误条数下降才算进展。
- passed：立即结束修复，第二次通过仍算成功。整局观察已在范围内时，用通过的候选进入实机。
- stopped：按stopReason说明重复候选或两次耗尽，交付剩余错误；不新建运行规避限制。
- blocked/error：结束本运行，说明输入/环境或工具问题；不能在原运行内改Intent、Context或规则来使候选通过。
- 工具调用失败：不推断成功，先get确认保存状态；发现存档不完整则保留现场并报告，不能覆盖历史或盲目重提。
若模型无法产出候选、需求有歧义或约束疑似无解，停止并向用户说明，保留runId；不要编造候选或成功状态。
只改候选，不修改需求、校验器或正式关卡来通过。停止时交付runId、次数、运行状态/停止原因、最后候选与报告路径，区分运行status和currentReport.status。所有通过仅代表静态检查。当前没有后台无人值守服务；流程依赖具备工具权限并执行本skill的会话。
## 候选关卡试玩

用户要求实机观察时，从编辑模式的 **Arena Demo > PCG > 手动试玩候选关卡** 选择本轮候选 JSON。菜单先检查运行时兼容性，再用文件快照和场景配置开局。按 R 或点「重新开始」会重用同一份候选和种子。修改文件后重新从菜单选取。静态报告由工作台步骤③产生；只有 scope=static、status=passed 且指纹匹配，实机按钮才可用，点击后调用 ValidateInputs 核对当前输入。实机使用 ArenaDemo 场景绑定配置。工作台“手动进局试玩”使用当前快照和 Context 种子（0 时 Runtime 实际使用 1）。

[试玩步骤与三波样本](../../../Assets/ArenaDemo/README.md#手动试玩候选关卡)给出了预期和 PlayMode 测试名。固定回归只核对该归档样本。交付其他候选的观测时，应注明具体候选、种子、操作方式和实际记录。评估难度、自动打分与按表现调参仍是后续工作。

## 仅核对刷怪波次

用户要求实机核对时，读取所选候选的完整原始文本，保留静态校验的来源，选定正整数种子并记录。用编辑模式下的 `pcg_start_wave_check` 传入两个参数 `candidateJson`（文本）和 `seed`（1 至 4294967295）。保存返回的 `runId`。手动入口为 **Arena Demo > PCG > 候选自动运行观察**，选择「仅核对刷怪波次」模式，再选择本地文件和正整数种子。

用 `pcg_get_wave_check(runId)` 读取进展，遇到播放模式切换时等编辑器重新连接。只在 `running` 时继续等候。终态按实际报告交付，附候选指纹、种子、逐波时间与类型数、报告路径。逐波时间和数量只核对关卡安排的出生。整局报告中 spawned 统计计划波次已生成数，killed 和 remaining 包含技能召唤的敌人。归档位于 `Pcg/PlayRuns/<runId>/`。

- `passed` 表示各波实际出生和候选相符。`mismatch` 表示有实测差异，保留复现材料供排查。
- `incomplete` 表示尚有波次未验证时对局已结束。`observed=false` 的行没有实测结论。
- `invalid` 表示输入未通过检查。`error`、`timeout`、`canceled` 分别记录运行故障、超时、取消。读取 message，勿用未完成报告决定难度或擅自重提。

观测用场景默认玩法参数，圆圈固定在地面中心，观测到最后一波即结束。静态 Intent/Context 校验和难度评估有独立含义。详细操作见[项目说明](../../../Assets/ArenaDemo/README.md#仅核对刷怪波次)。

## 跑完整局观察胜负

普通生成静态通过（含获授权修复后通过），或用户单独要求观察整局时，在编辑模式调用 `pcg_start_match_observation(candidateJson, seed)`。传入完整候选文本与正整数种子，保存返回的 runId，用 `pcg_get_wave_check(runId)` 读取同一运行，只在 status 为 running 时继续等候。手动入口为 Unity 顶部 **Arena Demo > PCG > 候选自动运行观察**，选择「跑完整局观察胜负」。工作台通过静态校验并复检当前输入后，可点击“送入自动运行观察”预填快照及 Context 种子，默认整局模式，由用户手动点击开始；种子为 0 时明确提示填写正整数。工作台快照与本地文件是互斥来源。窗口运行中刷新状态，提供战报摘要和可展开的原始报告 JSON。

本模式在最后一波出现后继续运行。整体 status=completed 表示确实观察到了胜负。waveStatus=passed 表示所有波次已核实，若提前失守则可能是 incomplete。match.observed 为真时才使用 outcome、elapsedSeconds、baseHealth/baseMaxHealth、spawned、killed 与 remaining。遇到 mismatch、error、timeout 或 canceled 时保留报告与原因，停止本次观察。提前失守时分别说明实际败局及未能观察的波次。

注明策略 center-hold-v1、种子、候选指纹和实际报告路径。比较两份报告时核对运行条件。单局数据描述该策略与种子下的表现。菜单、复现步骤与代码阅读顺序见[项目说明](../../../Assets/ArenaDemo/README.md#跑完整局观察胜负)。

## 随工作流维护

开发或调整本工作流时，核对工具入口、输入格式、状态处理、停止条件和已实现范围；变化时同步更新本文件及相关维护文档。数值规则与目录仍从真实工具获取，避免在 skill 重复维护。
交付时简要反馈 skill 更新内容、相关验证结果及尚未覆盖的边界；无需改动时说明原因。尚未实现或验证的后续能力保持为计划，不写成可执行步骤。
