# PCG 候选校验实施计划

> 历史实施计划：原菜单入口已合并为 Arena Demo > PCG > 关卡生成与静态校验。现行工作台开窗自动获取缺失的 Context，文件导入仅支持 Intent 和候选；现行操作见 [PCG 候选静态校验](PCG候选静态校验.md)。

日期：2026-10-31。用户已授权实现本阶段，并允许 GPT-6.1 Sol 子代理执行明确范围的实现。主代理负责边界、独立审查和 Unity 验收。

## 本阶段结果

输入 Intent、生成上下文快照和候选关卡 JSON，输出结构化静态校验报告并保存本次输入快照。Unity 菜单与 Pipeline/MCP 调用同一个 C# 入口。完成一次错误候选 -> 报告 -> 修改候选 -> 校验通过的演示。生成模型 API、自动修复调度和任意候选的实机难度评分留到后续阶段。

## 三份输入

- Context：已有生成上下文，表示怪物目录、基础玩法参数和本版本生成规则。使用工具实际返回的快照。
- Intent：本次希望生成什么。最小格式为 `schemaVersion: 1`、`levelId`、`waveCount`、`allowedMonsterIds`。`waveCount=0` 表示在规则范围内选择，2～5 表示必须等于此波数；空 ID 数组表示允许当前上下文中的全部怪物，非空数组必须是上下文目录的子集。允许使用不等于每种必须出现。levelId 必须等于上下文的参考关卡 ID。暂不引入无法客观验收的难度等级。
- Candidate：沿用当前 LevelData JSON（schemaVersion、levelId、waves、groups）。Intent 和候选分别表达要求与结果，不修改关卡运行时结构。

## 统一规则

2～5 波；第 n 波合计数量为 `[min(10*n,120), min(10*n*n,120)]`。继续使用 WaveGenerationRules.GetCountBounds，累加使用足够大的整数类型。第一波 delaySeconds=5，之后各波=15；是相对于上一波计划时间，不等待清场。将时间规则补到生成上下文，并更新 rulesetId，不能沿用旧标识改变语义。

运行时通用加载只检查可运行性；PCG 特定波数、数量区间、固定时间和 Intent 约束由编辑器 PCG 层校验。一个不满足 PCG 规则但可运行的手工关卡，仍可使用运行时加载入口。

## 报告与错误归属

- 单条问题包含稳定 code、stage、severity、JSON Pointer path、message，以及机器可读 actual / expected。对第二波总数 45 的问题应明确给出范围 20～40。
- 报告包含 reportSchemaVersion、validatorVersion、validationId、创建时间、candidateHash、intentHash、contextHash、currentContextHash、rulesetId、scope=static、status、已完成阶段及 issues。
- status：passed（静态检查完成且通过）、rejected（候选内容不合法）、blocked（Intent/上下文不合法或已过期，需修正生成依据）、error（目录读取或工具内部故障）。失败时不能宣称未执行的检查通过。
- 独立错误尽量一次收集。JSON 语法破损或字段类型错误时，不基于默认补零值推导无意义的数量错误。
- 校验逻辑返回问题集合；运行时现有 Parse / Validate / FromLevel 保持失败时抛异常的调用方式，由同一校验核心生成错误，避免重复维护基础规则。不解析中文异常文本来生成错误代码。

## 上下文与指纹

收到上下文后验证其指纹，再根据保存的 request 获取当前上下文并比较；规则、怪物数值或筛选发生变化，明确报告上下文过期。校验使用程序生成的当前上下文，不信任候选携带的规则。

候选和 Intent 指纹使用原始输入文本的 UTF-8 SHA-256，所以空格或换行变化也会改变指纹；说明它标识输入文本，不能声称它证明玩法语义唯一。Context 继续使用现有序列化内容的指纹口径。指纹不是版本号，也不能代替输入快照。

每次菜单/MCP 校验由程序生成 validationId，保存到项目根目录 `Pcg/ValidationRuns/<validationId>/`，包含 candidate.json、intent.json、context.json、report.json。新调用写新目录，不覆盖旧记录；可按需纳入 Git，Unity 不导入这些开发过程文件。输入中的 levelId 不得用于拼接输出文件路径。未成功读取当前上下文时，报告对应标识为空，不能伪造。

## 工具与实现边界

新增共享请求类型，包含 candidateJson、intentJson、contextJson；菜单输入和 Pipeline command 使用同一类型。默认 Intent 模板由当前上下文生成，窗口可获取上下文/模板、粘贴或读取三个输入文件、校验并查看/复制报告。输入修改后清除旧报告。使用 Newtonsoft 序列化包含多种值类型的报告，实际核对 Pipeline 返回 JSON。

建议入口：`pcg_validate_candidate`；Unity 菜单 `Arena Demo/PCG/校验候选关卡`。参数的中文标签和用途清晰；新增字段应同时可用于菜单与 MCP。纯校验方法不写文件，菜单与 MCP 的公共入口完成快照保存，测试可调用纯方法。

新增小型契约说明、有效及无效候选示例和 Intent 示例，放在 `Pcg/Examples/`，不放进正式 Resources。先用可执行 C# 检查保证契约；本轮不构造通用 JSON Schema 引擎，也不暗示已支持未执行的 Schema 关键字。

## 验收

1. 现有默认关卡、怪物数值、ECS 组件、系统、系统顺序及生命周期不改变。
2. 合法两波及五波候选通过；超过最大数量、低于最小数量、错误波数、错误延迟、未知/未允许怪物、错误 levelId、错误类型/缺字段/空数组被拒绝。
3. 第四波 120 合法、121 不合法；固定 Intent 波数与候选不符被拒绝；允许列表不代表强制全部出现。
4. 多处可独立检查的错误一次返回；不因缺字段而产生补零后的伪错误；上下文过期/篡改、Intent 不合法及工具故障有不同归属。
5. 输入不被修改；重复纯校验的问题和内容指纹稳定；改内容后指纹变化。快照可回读且不覆盖旧记录。
6. 原有 EditMode/PlayMode 回归、实际 Pipeline 命令和菜单窗口通过；在真实命令上完成错误候选到修正候选的校验演示，并检查落盘报告与返回值一致。

## 协作边界

实现子代理负责 C#、测试、示例、使用文档；主代理维护本计划并独立验收。子代理不操作 Unity 编辑器/CLI，避免编译、测试与临时审查互相干扰。已有未提交改动全部保留，不自动提交 Git。

## 实施结果（2026-10-31）

本阶段已完成。GPT-6.1 Sol 子代理写入主要实现，主代理审查并完成独立 Unity 验收；审批服务短暂不可用后重试恢复，后续检查实际执行。

审查补充：共享完整怪物目录校验、与地区无关的数字读取、未知字段与 JSON Pointer 转义、上下文参数在两个窗口自动绘制、JSON 输入区滚动及旧报告清理。测试程序集显式引用 `Newtonsoft.Json.dll` 与 NUnit；移除了把 DLL 误写为 asmdef 名称的引用。

验收结果：75/75 EditMode（其中候选校验 32 项），1/1 PlayMode；Unity `compilationFailed=false`、当前 Console 错误/警告均为 0。默认关卡和怪物资源字节不变，ECS 组件、系统和生命周期代码未改变。无缺失的新资源 meta，Git diff 空白检查通过。

真实 Pipeline 入口拒绝第二波合计 45 只，改为 40 只后通过；typed actual/expected、输入哈希、快照内容与保存报告一致，旧上下文被阻止。实际菜单获取模板、错误/修正候选校验、复制及编辑后清除旧报告通过。文件选择对话框未自动操作，验收向窗口直接填入了原始示例文本。

操作、报告入口和验证数据见 [PCG 候选静态校验](PCG候选静态校验.md)。本次完成静态验证和现有试玩回归；生成 API、自动修复调度、任意候选实机评估与难度评分仍未实现。
