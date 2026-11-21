# 三波初稿记录

这是一份已生成并通过静态校验的候选，不是正在运行的正式关卡。

- `request.json`：用户原始需求及本次原始 Intent/Context 文本。
- `intent.json`、`context.json`：整理出的 v2 要求及 Unity 读取的真实资料。
- `generation-task.json`、`generation-prompt.txt`：通过 `pcg_prepare_generation` 返回的任务与提示；ready 只代表输入可生成。
- `candidate.json`、`design-notes.md`：GPT-6.1 Sol 子代理根据任务生成的初稿与当时的解释，未由 C# 固定算法填数。
- `report.json`：随后通过真实 Unity `pcg_validate_candidate` 验证的 passed 报告，scope=static；不是实机评估报告。

三波总数10、24、36；快速怪0、3、6。原始文件和提示指纹保留，方便比较后续版本；此记录不能保证模型下次产生相同结果。

`design-notes.md` 中“未运行校验”描述的是生成代理交稿当时。之后根代理已执行静态校验，结果见 report.json；尚未执行本候选的 PlayMode 试玩。

完整操作及字段说明见 [Intent 到配置初稿](../../../Assets/ArenaDemo/Docs/Intent到配置初稿.md)。当前 Context 将来可能过期；重新生成时从工具获取新资料，不修改旧快照来伪造新结果。
