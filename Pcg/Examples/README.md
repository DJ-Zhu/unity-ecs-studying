# 静态校验最小示例

这些文件是开发输入，不是正式 Resources，也不会自动替换试玩关卡。示例基于默认关卡 ID 1、目录怪物 1001。若当前配置变化，应重新获取上下文并调整 Intent/候选。

1. 打开 Unity 菜单 `Arena Demo/PCG/关卡生成与静态校验`，确认步骤①已自动获取上下文并显示摘要。空白 Intent 会填入 v2 模板。环境变化时点击「重新获取上下文」，由工具生成 contentHash。
2. 在步骤②导入 `intent.json`，在步骤③导入 `candidate-bad.json`。点击“校验并保存快照”，预期 rejected，第二波 `/waves/1/groups` 的 `WAVE_TOTAL_OUT_OF_RANGE`：actual=45，expected={min:20,max:40}。
3. 在步骤③导入 `candidate-good.json` 再校验，预期 passed。两次调用生成不同 validationId 和两个独立快照目录。

旧版 `intent.json` 保留四字段兼容性示例：`schemaVersion:1`，`levelId` 等于上下文参考 ID，`waveCount:0` 或 2～5，`allowedMonsterIds` 为上下文 ID 子集。0 表示在 2～5 波中选择；空数组允许全部目录怪物。允许使用不表示必须出现。

新增 `three-wave-intent.json` 使用 Intent v2，表达三波、快速怪第二波登场、第三波只数增加且不超过40%。`preferences` 只指导生成；`monsterWaveConstraints`、`monsterCountIncreases` 由程序检查。操作、字段及实际初稿见 [Intent 到配置初稿](../../Assets/ArenaDemo/Docs/Intent到配置初稿.md)。旧版两波候选不满足这份三波 Intent，不能交叉使用后仍期待 passed。

候选使用 LevelData 的完整字段；整数不接受字符串或小数，时间为有限非负数。未知字段被拒绝。运行时通用校验与 PCG 业务校验分层：手工关卡仍可以使用任意非空波数、可运行的数量和非负延迟；PCG 限定 2～5 波，第 n 波总数为 `[min(10*n,120), min(10*n*n,120)]`，第一波延迟 5 秒，之后 15 秒（相对于前一波计划时间，不等待清场）。

Pipeline 入口为 `pcg_validate_candidate`，共享 request 对象包含 `candidateJson`、`intentJson`、`contextJson` 三份原始文本。返回的是报告对象，actual/expected 保留数字、数组和对象类型；不是中文错误文本或双重编码 JSON 字符串。获取上下文使用 `pcg_get_generation_context`。

每次菜单/命令校验保存 `Pcg/ValidationRuns/<validationId>/candidate.json`、`intent.json`、`context.json`、`report.json`。目录名由程序生成，与 levelId 无关；不覆盖旧记录。纯方法 `CandidateValidationService.Validate` 不写文件，`Execute` 才保存快照。关联输入更改后窗口清除旧报告。静态通过且指纹匹配时，工作台在实机前复检输入；可将快照及种子送入自动观察窗口（手动确认开始），也可手动进局试玩。

报告 `scope=static`。passed 仅表示当前输入通过静态契约、运行时可转换性和生成规则检查，不表示已完成实机玩法/性能/难度测试。rejected 属于候选问题，blocked 属于 Intent/上下文问题（包括过期），error 属于当前目录、工具或保存故障。completedStages 只记录实际完成的阶段，不将跳过的阶段宣称通过。

候选和 Intent 哈希标识原始 UTF-8 文本，空白变化也会改变哈希；不证明玩法语义唯一。Context 延续 typed JsonUtility 内容指纹口径；先验证完整字段/类型/指纹，再重新读取当前上下文比较，实际规则来自程序。哈希不是身份认证，也不代替版本及输入快照。

`pcg_prepare_generation` 接收 userRequest、intentJson、contextJson，先返回 scope=inputs 的输入报告，通过后才输出 ready 和生成提示。模型由当前 AI 会话承担，菜单可复制任务；该命令本身不调用模型。它与候选校验的 scope=static 必须区分。

候选生成与返修通过外部 AI 协作，C# 负责校验和有限修复记录。通用 JSON Schema 引擎与自动难度评分仍未实现。正式资源和 ECS 生命周期不由此工具修改。
