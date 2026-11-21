# 单次修复学习演示（2026-11-02）

本目录是人为制造一个错误后的流程演示，不是用户确认采用的新正式关卡。

- candidate-before.json：在旧三波初稿的副本中把第三波快速怪增加为30只，造成50%占比，超过Intent的40%上限。
- intent.json / context.json：原始需求约束与工具重新取得的真实资料。
- repair-01/request.json / task.json / prompt.txt：修复准备的实际输入、返回任务及提示；任务内真实校验报告为rejected。
- repair-01/candidate.json / changes.md：GPT-6.1 Terra提出的单次修改；changes保留提交时“尚待验收”的说明。
- repair-01/report.json：随后由根Agent调用Unity得到的最终报告，static/passed，ID b8446257f99f46978f98499503cde65d。

只改第三波快速怪30→20，普通怪仍30，占比40%。原始Intent/Context指纹一致。静态通过不代表软偏好和难度体验通过；没有覆盖Resources关卡，没有运行自动修复循环。