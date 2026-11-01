using Unity.Pipeline.Commands;

namespace ArenaDemo.Editor.Pcg
{
    public static class PcgCommands
    {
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
