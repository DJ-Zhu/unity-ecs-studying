---
name: arena-pcg-draft
description: 为本项目 ArenaDemo 澄清 PCG 需求、整理 Intent、结合真实 Context 生成候选关卡初稿并静态检查；用于配置初稿及获授权的单次或有限修复流程。
---

# Arena PCG 初稿

当前 AI 会话担任协调与生成者；这份 skill 是操作说明，不是独立后台服务。
范围为需求澄清 → Intent → Context → 生成初稿 → 静态检查与报告。另支持获授权的单次修复，以及由会话协调、C#计数与归档的最多两次修复。编辑器支持手动载入候选试玩，指定三波样本有真实场景回归。自动难度评估仍待开发。
用户只要求讨论时，只分析与澄清，不落盘、不执行生成和校验。

## 先读资料与发现入口

所有项目路径均相对项目根解析。本文件到项目根为三级：
- [维护说明](../../../Assets/ArenaDemo/Docs/Intent到配置初稿.md)：操作、v2 字段及状态语义。
- [Intent v2 示例](../../../Pcg/Examples/three-wave-intent.json)：参考结构，不照搬示例需求或数字。
- [静态检查说明](../../../Assets/ArenaDemo/Docs/PCG候选静态校验.md)：检查边界与快照。
格式或行为有疑问时读 `Assets/ArenaDemo/Editor/Pcg/` 当前代码；怪物目录、数量范围、等待时间和指纹从真实 Context 获取，不在本 skill 固化。

优先发现当前 MCP 可用工具及其 schema：`pcg_get_generation_context`、`pcg_prepare_generation`、`pcg_validate_candidate`、`pcg_prepare_repair`、`pcg_start_repair_run`、`pcg_submit_repair`、`pcg_get_repair_run`。
CLI 可先 `Get-Command unity -ErrorAction SilentlyContinue`，或检查本机候选 `$env:LOCALAPPDATA\Unity\bin\unity.exe`；不要写死账号目录或端口。
使用实际可用的可执行文件：
```powershell
& $unityExe pipeline editors --json
& $unityExe command --query pcg --json --project-path $projectRoot
```
`pipeline editors` 用于发现编辑器，无需 `--project-path`；核对它返回的项目，再按发现的命令 schema 调用，其他项目命令的 `--project-path` 指向当前工作区。
若工具不可用，说明实际故障并给出菜单 **Arena Demo > PCG > 准备配置初稿**：用户获取上下文、检查输入并复制 AI 生成任务，再粘贴候选校验。不编造上下文或通过结果。

## 需求与输入

先调用上下文入口取得本次真实 `liveContext`，再针对影响设计的缺口集中追问一两项；固定规则不用问用户。
保留用户原话，区分三层：原始需求；可表达且必须满足的硬约束；`preferences` 软指导。
用户已明确的选择无需重问；已授权自由选择的细节在合法范围内补齐并解释。模板默认不代表用户确认。
遇到歧义、冲突或当前不支持的硬要求，说明缺口并等用户决定；不得降为软偏好、改写要求或修改 Context 绕过校验。

根据用户要求和真实 Context 整理 v2 Intent，参考维护文档与示例的完整字段；不把示例当默认关卡。
`preferences` 不能替代程序可表达的硬约束，也不代表已被静态验收。未支持的新语义需要另行讨论代码能力。
执行获授权的初稿任务时，在 `Pcg/Drafts/<唯一run目录>/` 保存原始需求、Intent、完整 Context；目录使用时间加随机标识，避免覆盖旧记录。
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
把返回报告保存在本次 Drafts 目录。工具另在 `Pcg/ValidationRuns/<validationId>/` 归档校验输入与报告；保留路径和返回证据。

按实际状态结束本轮：
- `blocked`：先报告 Intent/Context 的问题；若资料 stale，重新取得 Context，保留原始需求并重核 Intent。需要用户决定时停等。
- `error`：报告工具或目录故障，不把它说成候选设计失败。
- `rejected`：如实交付失败初稿及问题，不自动循环修复、不偷偷修改要求。
- `passed`：交付候选、设计说明、输入与报告路径，附 validationId、scope/status 和实际返回的版本/指纹证据。

明确本轮仅静态检查；通过不代表软偏好、难度、胜率或实机体验已验证。没有实际报告时说明尚未验证。
不得自动 commit/push 或切换正式关卡；进一步修复、实机评估与正式应用按用户后续任务处理。

## 单次修复（用户已要求修复时）

先读[单次修复说明](../../../Assets/ArenaDemo/Docs/从错误报告到单次修复.md)。当前只处理一次，不擅自开启循环。
使用原始用户需求、失败候选、原始 Intent 和 Context 调用 `pcg_prepare_repair`，请求字段为 `userRequest`、`candidateJson`、`intentJson`、`contextJson`（后三者是 JSON 文本）。不要传旧报告；工具会重新校验。
- `ready`：报告仍为 rejected，表示可交给 AI 修复，不代表修复通过。
- `passed`：无需修复；`blocked`：先解决输入；`error`：先解决工具。后三种均无修复提示，不能拿剪贴板旧任务继续。
读取实际 `repairPrompt`，只修改候选，保留用户要求和原始 Intent/Context，不改规则、代码或正式资源来绕过错误。约束无解或语义冲突时停下来说明。
在本次 `Pcg/Drafts/<run>/repair-01/` 保存请求、返回任务、新候选和单独的改动说明，保留旧候选；调用 `pcg_validate_candidate` 使用同一 Intent/Context 验收，保存实际报告。准备工具不落盘，需要会话保存；校验工具另存 ValidationRuns。
单次任务无论通过还是失败，都如实交付后结束。用户要求有限循环时使用下节入口；不把静态通过说成实机验证。

## 有限修复（用户要求修复循环时）

先读[有限修复说明](../../../Assets/ArenaDemo/Docs/有限修复的记录与停止.md)。当前会话协调模型；C#负责记录、校验、预算和停止决策。
用用户原话及三份原始JSON调用 `pcg_start_repair_run`，保存返回runId。工具自动在 `Pcg/RepairRuns/<runId>/` 归档，初稿为attempt-00，不消耗修复次数。中断或换对话时先用 `pcg_get_repair_run` 读取同一记录，不重新start重置预算。读取状态本身不会重新校验环境。
仅当返回status=ready且nextTask存在时，读取实际nextTask.repairPrompt生成一次候选和修改说明。调用 `pcg_submit_repair`，request包含runId、expectedAttempt（当前attemptsUsed+1）、candidateJson（完整JSON文本）、changeSummary。工具使用锁定的原始Intent/Context重新校验并存档；循环验收不要绕去独立校验入口，否则运行次数不会推进。
- ready：还有机会，依据新的任务继续；不能假定错误条数下降才算进展。
- passed：立即交付结束，第二次修复通过仍算成功。
- stopped：按stopReason说明重复候选或两次耗尽，交付剩余错误；不新建运行规避限制。
- blocked/error：结束本运行，说明输入/环境或工具问题；不能在原运行内改Intent、Context或规则来使候选通过。
- 工具调用失败：不推断成功，先get确认保存状态；发现存档不完整则保留现场并报告，不能覆盖历史或盲目重提。
若模型无法产出候选、需求有歧义或约束疑似无解，停止并向用户说明，保留runId；不要编造候选或成功状态。
只改候选，不修改需求、校验器或正式关卡来通过。停止时交付runId、次数、运行状态/停止原因、最后候选与报告路径，区分运行status和currentReport.status。所有通过仅代表静态检查。当前没有后台无人值守服务；流程依赖具备工具权限并执行本skill的会话。
## 候选关卡试玩

用户要求实机观察时，从编辑模式的 **Arena Demo > PCG > 试玩候选关卡** 选择本轮候选 JSON。菜单先检查运行时兼容性，再用文件快照和场景配置开局。按 R 或点「重新开始」会重用同一份候选和种子。修改文件后重新从菜单选取。静态报告仍由校验入口产生。

[试玩步骤与三波样本](../../../Assets/ArenaDemo/README.md#试玩候选关卡)给出了预期和 PlayMode 测试名。自动回归只核对该归档样本。交付其他候选的观测时，应注明具体候选、种子、操作方式和实际记录。评估难度、自动打分与按表现调参仍是后续工作。

## 随工作流维护

开发或调整本工作流时，核对工具入口、输入格式、状态处理、停止条件和已实现范围；变化时同步更新本文件及相关维护文档。数值规则与目录仍从真实工具获取，避免在 skill 重复维护。
交付时简要反馈 skill 更新内容、相关验证结果及尚未覆盖的边界；无需改动时说明原因。尚未实现或验证的后续能力保持为计划，不写成可执行步骤。
