# PCG 候选静态校验

菜单入口：**Arena Demo > PCG > 关卡生成与静态校验**，不需要进入 Play Mode。菜单与 Pipeline 的 `pcg_validate_candidate` 共用 `CandidateValidationRequest` 和 C# 命令入口，输入三份原始 JSON，保存独立快照及结构化报告。完整字段约定见 [示例与契约](../../../Pcg/Examples/README.md)。

2026-11-01 已增加 Intent v2 和生成任务入口（现集成于工作台步骤②），详见 [Intent 到配置初稿](Intent到配置初稿.md)。下文 v1 示例仍可读取，历史验收数字保留；当前模板默认 v2，validatorVersion 为 pcg-static-2。准备生成只检查输入（scope=inputs），后续候选检查才是 scope=static。

## 先操作一遍

1. 开窗确认步骤①自动获取的上下文摘要。工具读取实际导出的怪物数据和参考基础配置，Intent 为空时才填模板。展开「上下文参数与原始 JSON」可查看原文或调参。参数变化或获取失败时清空 Context 和旧报告，保留已有 Intent。调参后点击「重新获取上下文」。
2. 在步骤③点击“导入 JSON”，选择项目根目录 `Pcg/Examples/candidate-bad.json`，点击“校验并保存快照”。报告应为 `rejected`，第二波合计 45 只，允许范围是 20～40。
3. 换成 `Pcg/Examples/candidate-good.json` 再校验：第二波改为 40 只，结果为 `passed`。这两份示例都只用普通怪，便于观察数量约束。
4. 每次校验在 `Pcg/ValidationRuns/<validationId>/` 保存 candidate、intent、context、report 四个 JSON。修改关联输入会清空窗口旧报告，历史记录仍可查看。报告展示状态条及 code、stage、path、message、actual、expected，原始报告 JSON 默认折叠。

候选可另存为独立 JSON。静态报告 scope=static、status=passed 且指纹匹配时，可点击“送入自动运行观察”或“手动进局试玩”，入口会先调用 ValidateInputs 复检当前 Context/Intent。实机使用 ArenaDemo 场景绑定配置；自动观察仅预填快照和种子，须手动开始。候选被拒绝时进入步骤④有限修复。点击「退出当前返修」后保留输入、清空旧报告，需在步骤③重新静态校验才能使用实机入口。

## Intent 是单独的一份要求

Context 表示本次能用哪些数据、当前规则是什么；Intent 表示这次具体想要什么；Candidate 是给出的具体配置。

```json
{
  "schemaVersion": 1,
  "levelId": 1,
  "waveCount": 3,
  "allowedMonsterIds": [1001, 1002]
}
```

这份 Intent 要求恰好三波，只允许使用 1001、1002，不要求两种都出现。若候选只有两波，即使它满足全局的 2～5 波规则，也会得到 `INTENT_WAVE_MISMATCH`。模板的 `waveCount=0` 表示在 2～5 波内自由选择，空 `allowedMonsterIds` 表示允许筛选后目录中的全部类型。

本轮尚未定义可测量的难度目标，因此没有加入“简单/困难”等无法验收的字段。以后有实机指标再扩展 Intent，并同步更改契约和校验。Intent 是生成与校验输入，不传入 ECS；游戏仍只使用最终关卡配置。

## 报告怎么读

| status | 含义 | 处理方向 |
| --- | --- | --- |
| passed | 已执行的静态检查通过 | 可以进入后续实机测试 |
| rejected | 候选配置违反约定 | 按 issues 修正候选 |
| blocked | Intent 或上下文无效、过期 | 先修正要求或重新获取上下文 |
| error | 目录、工具或保存过程出错 | 排查数据源或工具；不能当作难度不合格 |

例如第二波 45 只会返回 `code=WAVE_TOTAL_OUT_OF_RANGE`、`path=/waves/1/groups`、`actual=45`、`expected={min:20,max:40}`。数组索引从 0 开始，所以 `/waves/1` 指第二波。`stage` 区分问题属于哪份输入及哪个检查阶段，`completedStages` 表示实际执行完的阶段，不等于这些阶段全部通过。

`candidateHash` 和 `intentHash` 标识原始文本，改空白也会改变；`contextHash` 标识提供的上下文，`currentContextHash` 标识校验时读取的当前上下文。哈希配合保存的输入定位一次校验，不替代版本号。规则语义改动要更新 rulesetId，校验实现改动要维护 validatorVersion，格式不兼容时要更新相应 schemaVersion。本轮未把 Git 提交、玩法代码版本或操作策略记录成正式运行报告，这些属于下一阶段的实机执行记录。

## 代码入口

代码职责：`LevelValidation` 负责关卡格式及运行时基础范围，`ArenaContentValidation` 负责完整已导出怪物目录与候选引用，现有 `LevelJson.Parse/Validate` 和 `ArenaContent.FromLevel` 保持失败抛异常的接口；PCG 层使用相同问题数据而不解析异常中文。`GenerationContextService` 生成并校验当前目录，`CandidateValidationService.Validate` 纯校验，`Execute` 保存，窗口仅输入/展示。

阶段顺序为 context.integrity → context.current → catalog → intent → candidate.structure → candidate.runtime → candidate.pcg。目录损坏归 error；上下文无效/过期及 Intent 不合法归 blocked；候选错误归 rejected。结构损坏时不使用补零值推导后续业务错误。相互独立的结构或业务问题尽量一次收集。

生成规则版本为 `wave-count-delay-2026-10-31-r2`，增加明确时间约束。旧上下文可能缺字段或指纹不兼容，应重新获取并确认 Intent，不能通过修改 rules/contentHash 绕过当前程序规则。

建议先看 `CandidateValidationModels.cs` 理解三份输入与输出，再看 `CandidateValidationService.Validate` 的阶段顺序，最后看 `ValidateBusiness` 如何把规则转成问题集合。`LevelValidation` 的 JSON 解析细节可以后看，不需要逐行手敲窗口代码。

## 本轮实际验收（2026-10-31）

- Unity 编译成功；75 项 EditMode 测试全部通过，包含 32 项候选校验测试与已有 ECS、怪物配置、生成上下文回归。
- 真实 Pipeline 调用完成第二波 45 → 40 的拒绝/通过流程。数值型 actual/expected、JSON Pointer、原始文本指纹和四份快照均核对一致；不同调用未覆盖旧目录；旧规则上下文被阻止继续校验。
- 实际菜单按钮获取模板、拒绝错误候选、通过修正候选、复制报告和修改文本清除旧结果均通过；窗口结果与共享校验核心及保存报告一致。验收脚本直接填入了示例文本，未自动操作操作系统的文件选择对话框。
- 1 项真实场景 PlayMode 回归通过：第一波约 5.0034 秒生成 10 只，第二波约 20.0005 秒累计生成 50 只；鼠标圆圈、获胜、失败、R 重开、HUD 重开及显示清理正常。1920×1080 截图中场地完整可见。自动测试使用三倍游戏时间，退出后恢复。
- 默认关卡与怪物 JSON 字节不变；ECS 组件、六个系统、系统顺序与生命周期代码未改动。

本轮 CLI 错误报告：`Pcg/ValidationRuns/a7aa5ad5133a4c7e83d55fc72a3b4cf4/report.json`；修正后报告：`Pcg/ValidationRuns/87ef929e399b4194b504e25ccba1c888/report.json`。详细测试证据在 `Logs/PcgStaticValidation/`，试玩证据在 `Logs/ArenaValidation/`。Logs 被 Git 忽略，过程快照可按需选择纳入 Git。

这里验证了静态工具和现有默认试玩回归；尚未把任意候选自动送入实机评估，也没有接入模型生成、自动修复调度或难度评分。不能把 `passed` 当成“这个候选已经试玩且好玩”。

## 历史版本验收：按钮反馈修正（2026-11-01）

现行工作台获取失败时清空 Context 和报告，保留已有 Intent。下述清除 Intent 的行为仅属于历史版本。

重复获取相同资料时，原窗口文本不变且没有成功反馈，容易让人以为未响应。本次补充按钮用途说明、就地成功提示及短暂通知；错误也在按钮下方显示，获取失败会清除旧 Context/Intent，保留候选文本。通过真实窗口事件检查首次获取、重复获取、非法路径、路径恢复，共 13 项断言通过；编译成功。证据位于 `Logs/PcgButtonFix/`。本次只调整编辑器交互，未重跑 PlayMode。
