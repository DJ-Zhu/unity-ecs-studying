# 三波候选闭环演示

演示需求由本轮会话拟定。第一波只有普通怪，第二波出 2 至 4 只快速怪，第三波快速怪比第二波多且占比最多四成。两次实机都使用种子 `20260918` 和 `center-hold-v1`，让圆圈一直守在基地中央。

| 路径 | 发生了什么 | 直接打开 |
| --- | --- | --- |
| 初稿直接通过 | AI 生成三波，数量为 10、22、33，快速怪为 0、3、6。静态通过后自动启动真实场景。三波均核对通过，第 51.95 秒获胜，基地剩余 83.61 / 200。 | [初稿](draft-candidate.json) · [静态报告](validation-response.json) · [整局报告](play-result.json) |
| 构造业务错误后修复 | 将第三波改成 14 / 33 只快速怪，超过四成。程序给出 `INTENT_MONSTER_SHARE`，AI 将其中 1 只换成普通怪。第一次提交后静态通过。修复版实机三波均核对通过，第 51.95 秒获胜，基地剩余 84.03 / 200。 | [失败报告](../../ValidationRuns/50b5b584fce74fb2bff5741ecc29fe8a/report.json) · [修复任务](../../RepairRuns/e0b10e9843e045c4839f5a80fda9eb75/attempt-00/next-task.json) · [修改说明](repair-design.md) · [整局报告](repair-play-result.json) |
| 构造越界字段并停止 | 加入候选格式不支持的 `baseHealth`，收到 `FIELD_UNKNOWN`。专门原样再提交一次，程序记录 `stopped / repeated_candidate`、`attemptsUsed=1`，没有下一份修复任务。 | [构造输入](stop-fixture.json) · [停止报告](stop-submit-response.json) |

## 按一次真实调用的顺序阅读

1. 先看[演示需求](user-request.txt)、[Intent](intent.json)和[Context](context.json)。对照哪些约束写进了 Intent，哪些来自 Unity 当前规则。然后打开[生成任务](generation-task.json)，看其中的 `generationPrompt` 如何引用这些资料，再对照[生成者说明](design.md)。
2. 看[静态校验请求](validation-request.json)和报告。业务失败分支可以对照[失败候选](repair-fixture.json)、[提交请求](repair-submit-request.json)和[提交返回](repair-submit-response.json)，看 C# 如何用同一 `runId` 按原意图复检。`attempt-00` 是初稿，`attempt-01` 是第一次修复。报告路径 `/waves/2/groups` 里的 `2` 按 JSON 数组从零数，对应第三波。
3. 打开[运行索引](run.json)。顶层的 `validationId` 和 `playRunId` 属于初稿直通案例。`repairRunId` 只跟踪有限修复，后续实机的 ID 在 `repairedExample.playRunId`。`stopTest.runId` 属于另一条专门测试停止条件的修复运行。跨工具对照时，同一份候选在静态报告和实机报告中的 `candidateHash` 应一致。进入实机后，先用 `waveStatus` 判断刷怪核对，再用 `match` 读取本局胜负与基地血量。

## 复现

在 Unity 顶部进入 **Arena Demo > PCG > 候选自动运行观察**，选择「跑完整局观察胜负」模式，选择[初稿](draft-candidate.json)或[修复候选](repaired-candidate.json)，种子填 `20260918`。点「开始整局观察」，等返回编辑模式后点「刷新结果」。两次运行的原始环境保存在 [初稿 request.json](../../PlayRuns/20261124T094121950-0f36f4b4/request.json) 和 [修复版 request.json](../../PlayRuns/20261124T094303274-79ecfcbb/request.json)，包括策略、Unity 版本、玩法程序集标识和怪物表指纹。同目录的 `scene-config.json` 保存场景参数。每次报告记录实际帧时间，耗时和终局血量以该次运行为准。
