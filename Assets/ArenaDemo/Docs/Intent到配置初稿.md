# Intent + Context → 配置初稿

当前 AI 会话负责生成，Unity C# 提供真实资料和校验。后续有限修复由会话协调，C#维护次数和停止状态；没有在编辑器内接入模型API，没有候选实机难度评估。正式 Resources 关卡不被覆盖。

MCP/CLI 通过 `pcg_prepare_repair` 准备单次修复，入口见[从错误报告到单次修复](从错误报告到单次修复.md)；最多两次的记录、继续与停止入口见[有限修复的记录与停止](有限修复的记录与停止.md)。单纯生成初稿不会自动进入修复，按用户任务选择。

## 操作

### 在新 AI 会话里使用

在本项目工作区开启 Codex 会话，可以说：

> 使用 $arena-pcg-draft，帮我生成四波关卡。前两波只有普通怪，快速怪从第三波开始，具体数量由你在规则范围内决定。

这类生成请求默认会在静态通过后进入 Unity 观察整局，并交付同一候选的实机报告。如果只想看配置，可以明确说“只要初稿，做完静态检查就停”。静态拒绝时按本次授权决定是否修复。

项目根目录 `AGENTS.md` 指向 `.agents/skills/arena-pcg-draft/SKILL.md`；后者保存需求引导、工具调用顺序和报告处理方式。该 skill 随仓库保存，适用的 Codex 会话可发现；普通聊天若不能访问项目，使用下方菜单复制任务的方式。

需求不明确时，Agent 应先获取当前目录和规则，再集中询问影响设计的关键选择；需求已经明确或用户允许自由选择时，直接整理 Intent 并继续。实际协调者是执行 skill 的 Agent，文件自身不运行后台任务。工具连接失败会说明故障，不把历史 Context 当成刚读取的资料。

### 从 Unity 菜单使用

1. 打开 **Arena Demo > PCG > 关卡生成与静态校验**，使用剪贴板协作模式。
2. 开窗确认步骤①自动获取的 Context 摘要。空白 Intent 会填入 v2 模板，非空 Intent 保留。展开「上下文参数与原始 JSON」可查看、复制 JSON 或调参。参数变化或获取失败会清空 Context 和旧报告，保留需求和已有 Intent。调参后点击「重新获取上下文」。
3. 对话明确要求后，填写或让 AI 整理 Intent。本次三波样例位于项目根目录 `Pcg/Examples/three-wave-intent.json`，可在步骤②导入 JSON，或使用“填充 Intent 模板”。
4. 填写原始需求后，点击“检查约束并复制「AI 生成 Prompt」到剪贴板”。输入有效才复制规则、格式、原始需求、Intent 和 Context；步骤②独立展示 scope=inputs 报告，失败时剪贴板保留原内容。
5. 把任务交给 AI，取得候选 JSON 和设计说明，在步骤③粘贴或导入候选 JSON 并点击“校验并保存快照”。通过且指纹匹配、输入复检通过后，可送入自动运行观察（预填快照和种子，手动开始）或手动进局试玩。拒绝时步骤④仅提供最多两轮有限修复，由用户开始并提交。在「历史返修记录」中按 ID 加载或刷新，ready 时只能刷新。ready 和终态均可「退出当前返修」，保留归档，按原 ID 恢复。退出后需重新静态校验。

有 MCP/CLI 的 AI 可以直接调用 `pcg_get_generation_context` → `pcg_prepare_generation` → 生成初稿 → `pcg_validate_candidate`。没有工具的模型通过复制任务、人工粘贴候选衔接。两者使用同一 C# 核心。

### Codex 与 Unity 使用不同 Windows 账户时

若当前会话无法读取 Unity CLI 或 Pipeline 连接凭据，请从日常 Windows 账户打开本项目和桌面版 Codex，在本地 Codex 会话使用已配置的官方 Unity MCP。调用 `pcg_get_generation_context` 并核对返回的 `contentHash`，确认连上当前编辑器后再继续。MCP 或 CLI 都不可用时，记录阻塞阶段和原始错误，可用上文的 Unity 菜单完成手动准备和校验。

## 需求引导

固定规则直接从 Context 获取，不再追问。用户没说且影响设计的事情，如波数、怪物首次登场，集中问一两项；用户允许自由选择的具体数量由生成器补齐并解释。遇到冲突或玩法不支持的要求先说明，不静默修改。模板默认值不等于用户确认；自然语言整理仍由会话完成，编辑器没有内置聊天机器人。

本次原话：“3波，快速怪从第二波开始入场，第二波零星几个，第三波多一点，但也不要超过这波怪物总数的四成”。按第三波快速怪只数高于第二波理解，40%仅约束第三波。“零星几个”未被偷偷转为固定2～4只上限，也没有增加胜率或难度目标。

## Intent v2 契约

旧 v1 四字段仍能读，但不能混入 v2 字段。新模板默认 v2；七个字段全部必填，未知字段和错误类型会被拒绝。

| 字段 | 含义 |
| --- | --- |
| schemaVersion | Intent版本2，不改变候选关卡的版本1 |
| levelId | 与Context参考关卡ID一致 |
| waveCount | 固定波数；0允许在规则范围内选择。填写按波约束时必须固定波数 |
| allowedMonsterIds | 允许目录子集；空数组允许全部；允许不等于必须出现 |
| preferences | 文字生成指导，不参与静态验收，无要求时空字符串 |
| monsterWaveConstraints | 每波每类怪物的数量范围及占比上限，无要求时空数组 |
| monsterCountIncreases | 指定后面一波该类怪物的只数必须严格增加，无要求时空数组 |

数量约束行包含 `waveIndex, monsterId, minCount, maxCount, maxShare`：波号从1开始，同波同怪只能一行；minCount=0允许缺席，minCount=1要求出现，maxCount=0禁止出现；maxCount=-1不增加额外上限，仍受Context限制；maxShare在0～1，1不增加比例限制，0.4为40%。同ID多组先合计，占比分母为本波全部怪物；缺席为零只。

递增行包含 `monsterId, fromWave, toWave`，要求toWave>fromWave，比较绝对只数而非占比。本次1002从2到3表示第三波快速怪必须多于第二波。

只实现这两种固定数据行，不是表达式引擎。检查格式、引用、范围、重复及局部明显矛盾，不保证任意多波组合均有解。超出现有能力的新语义需要扩展C#，不能填未知字段就宣称已经执行。

程序能检查数量和40%，不能严格判断“零星、适度”。生成者解释自己的选择；若用户后来明确为2～4只，填已有范围字段即可。没有独立AI评审器，passed不代表软偏好或真实难度已经通过。

## 入口、状态与版本

- `CandidateValidationModels.cs`：Intent和两种约束行。
- `IntentValidation.cs`：严格解析、局部矛盾检查、候选约束检查。
- `CandidateValidationService.ValidateInputs`：只有Intent/Context时先检查，报告scope=inputs，不产生candidateHash、不运行候选阶段。
- `GenerationTaskService.Build` / `pcg_prepare_generation`：输入request含userRequest（可空）、intentJson、contextJson；检查通过才输出status=ready和生成提示，不调用模型、不写资源。
- `pcg_validate_candidate`：候选产生后检查并保存四份快照，报告scope=static。

必须同时看scope和status：输入passed不等于候选passed。输入无效/过期为blocked，目录/工具问题为error，候选不满足要求为rejected。

版本：Intent v2、候选v1、Context v1、validatorVersion=pcg-static-2、workflowVersion=pcg-draft-1。本次未改Context规则及哈希口径。promptHash标记实际提示文本，包括原始需求；版本和哈希不能保证模型再次生成相同结果，所以保存实际初稿。

## 实际验收（2026-11-01）

`Pcg/Drafts/2026-11-01-three-waves/`保存原始需求、Intent、真实Context、生成任务/提示、候选、生成说明和报告。GPT-6.1 Sol生成代理读取工具任务后产出初稿，C#没有替它猜文字偏好。

| 波次 | 普通怪 | 快速怪 | 总数 | 快速怪占比 |
| --- | ---: | ---: | ---: | ---: |
| 1 | 10 | 0 | 10 | 0% |
| 2 | 21 | 3 | 24 | 12.5% |
| 3 | 30 | 6 | 36 | 约16.67% |

- Unity编译成功，108项EditMode测试全部通过，包含原有回归和新增检查。
- CLI准备生成任务返回ready，实际初稿校验passed，快照ID `6fb7f94350ee43a5a6ee1d7cb6154e24`。
- 12项窗口状态检查通过：需求保留、模板、复制、失败反馈、旧报告清除等。
- 实际点击复制任务和校验按钮通过；菜单快照ID `6a9e7dce01bc4a3f96dcea9508d6ea37`，与CLI输入指纹及结论一致。
- 测试覆盖40%临界/超限、提前或未出现、未递增、拆组绕过、非法Intent、旧版兼容及输入检查。

详细过程证据在Git忽略的`Logs/PcgDraft/`。未重新跑PlayMode，未把候选切为正式关卡；不能据此判断三波实机体验。

## 项目 skill 接入验收（2026-11-01）

根 `AGENTS.md` 和 `.agents/skills/arena-pcg-draft/SKILL.md` 已被当前 Codex 会话发现。官方 `skill-creator` 的 `quick_validate.py` 格式检查通过；Git 仅放行这份共享 skill，其他 `.agents` 内容继续忽略。skill 内链接均能解析到现有文档和示例。

两个未继承聊天历史的 GPT-6.1 Sol 代理完成行为验收：明确需求为四波、前两波只普通怪、第三波快速怪2～4只、第四波更多但不超过25%，生成总数10/24/36/48、快速怪0/0/3/6的候选，真实工具返回 `scope=static,status=passed`，validationId=`8a02fa25947f4a958131ef240a57b3ba`；模糊需求代理先获取当前Context，再询问波数与增加普通怪或加入快速怪的方向，没有生成文件或虚构用户回答。

验收期间出现编辑器连接不可用，代理正确报告工具故障并保留证据；根代理重新打开原项目后恢复，明确需求代理继续完成流程。过程资料在 `Logs/PcgSkillValidation/`，候选校验快照在 `Pcg/ValidationRuns/8a02fa25947f4a958131ef240a57b3ba/`。核对71个既有玩法、正式配置及编辑器工具文件指纹均未改变。本次不涉及玩法改动，未重跑整套Unity测试或实机试玩。
