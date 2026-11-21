# 项目指引

这是 Unity ArenaDemo / ECS 学习项目。先检查现状，再增量完成任务，保留用户已有的未提交改动。

涉及 PCG 需求引导、Intent、候选关卡初稿与静态检查时，先读取 [.agents/skills/arena-pcg-draft/SKILL.md](.agents/skills/arena-pcg-draft/SKILL.md)。

候选与过程资料放在项目根 Pcg 下；不得将生成候选自动替换为正式 Resources 关卡。具体格式、规则及支持能力以当前代码和工具返回为准，文档用于导航。

开发或调整 PCG 工作流时，同步核对并更新上述 skill 及其引用文档，尤其是工具入口、输入格式、状态处理、停止条件与已实现范围。交付时向用户简要说明本轮 skill 更新点及验证结果；若无需更新，说明原因。不要把尚未实现或验证的能力写成已可用。
