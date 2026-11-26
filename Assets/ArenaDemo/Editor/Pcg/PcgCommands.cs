using Unity.Pipeline.Commands;

namespace ArenaDemo.Editor.Pcg
{
    public static class PcgCommands
    {
        [CliCommand("pcg_start_wave_check", "在真实场景运行候选并核对逐波出生，返回运行 ID。",
            MainThreadRequired = true, Tags = new[] { "pcg" })]
        public static CandidateWaveReport StartWaveCheck(
            [CliArg("candidateJson", "完整候选关卡 JSON 文本。")] string candidateJson,
            [CliArg("seed", "本局正整数种子。")] long seed)
        {
            if (seed < 1 || seed > uint.MaxValue)
                throw new System.ArgumentOutOfRangeException(nameof(seed), "种子须在 1 至 4294967295 之间。");

            return CandidateWaveRun.Start(candidateJson, (uint)seed);
        }

        [CliCommand("pcg_start_match_observation", "以固定中心圆圈运行候选至胜负，记录基地血量等，返回运行 ID。",
            MainThreadRequired = true, Tags = new[] { "pcg" })]
        public static CandidateWaveReport StartMatchObservation(
            [CliArg("candidateJson", "完整候选关卡 JSON 文本。")] string candidateJson,
            [CliArg("seed", "本局正整数种子。")] long seed)
        {
            if (seed < 1 || seed > uint.MaxValue)
                throw new System.ArgumentOutOfRangeException(nameof(seed), "种子须在 1 至 4294967295 之间。");

            return CandidateWaveRun.StartMatchObservation(candidateJson, (uint)seed);
        }

        [CliCommand("pcg_get_wave_check", "按运行 ID 读取波次验证或整局观察的状态和结果；运行中可继续轮询。",
            MainThreadRequired = true, Tags = new[] { "pcg" })]
        public static CandidateWaveReport GetWaveCheck(
            [CliArg("runId", "启动波次验证或整局观察时返回的运行 ID。")] string runId)
            => CandidateWaveRun.Get(runId);

        [CliCommand("pcg_start_repair_run", "开始最多两次修复的运行，保存输入并决定下一步；不调用模型。",
            MainThreadRequired = true, Tags = new[] { "pcg" })]
        public static RepairRunSummary StartRepairRun([CliArg("request", "原始需求、初稿、Intent 与 Context JSON 文本。 ")] RepairTaskRequest request)
            => new RepairRunService().Start(request);

        [CliCommand("pcg_submit_repair", "提交候选，使用存档输入校验并执行停止决策。",
            MainThreadRequired = true, Tags = new[] { "pcg" })]
        public static RepairRunSummary SubmitRepair([CliArg("request", "runId、expectedAttempt（本次序号1或2）、candidateJson、changeSummary。 ")] RepairRunSubmitRequest request)
            => new RepairRunService().Submit(request);

        [CliCommand("pcg_get_repair_run", "只读获取运行状态和下一份任务。",
            MainThreadRequired = true, Tags = new[] { "pcg" })]
        public static RepairRunSummary GetRepairRun([CliArg("request", "runId。 ")] RepairRunGetRequest request)
            => new RepairRunService().Get(request?.runId);
        [CliCommand("pcg_prepare_repair", "重新静态校验并准备单次候选修复任务；不调用模型、不落盘、不修改资源。",
            MainThreadRequired = true, Tags = new[] { "pcg" })]
        public static RepairTask PrepareRepair(
            [CliArg("request", "包含 userRequest、candidateJson、intentJson、contextJson 原始文本；不接收外部报告。")]
            RepairTaskRequest request)
        {
            return RepairTaskService.Build(request);
        }

        [CliCommand("pcg_prepare_generation", "校验 Intent 与 Context 并组装 AI 生成任务；不调用模型、不改写资源。",
            MainThreadRequired = true, Tags = new[] { "pcg" })]
        public static GenerationTask PrepareGeneration(
            [CliArg("request", "包含 userRequest、intentJson、contextJson；原始需求可留空。")]
            GenerationTaskRequest request)
        {
            return GenerationTaskService.Build(request);
        }

        [CliCommand("pcg_validate_candidate", "静态校验候选、Intent 和上下文，并保存本次输入及报告；不修改玩法资源。",
            MainThreadRequired = true, Tags = new[] { "pcg" })]
        public static CandidateValidationReport ValidateCandidate(
            [CliArg("request", "包含 candidateJson、intentJson、contextJson 三份原始输入。")]
            CandidateValidationRequest request)
        {
            return CandidateValidationService.Execute(request);
        }

        [CliCommand("pcg_get_generation_context", "读取已导出的怪物配置、生成规则与数量区间；不修改资源。",
            MainThreadRequired = true, Tags = new[] { "pcg" })]
        public static GenerationContext GetGenerationContext(
            [CliArg("request", "筛选参数；省略时读取默认关卡配置及全部怪物。")]
            GenerationContextRequest request = null)
        {
            return GenerationContextService.Build(request);
        }
    }
}
