using System;
using System.Linq;
using ArenaDemo.Editor.Pcg;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEngine;

namespace ArenaDemo.Tests
{
    public sealed class RepairTaskTests
    {
        GenerationContext context;
        RepairTaskRequest request;

        [SetUp]
        public void SetUp()
        {
            context = GenerationContextService.Build();
            request = new RepairTaskRequest {
                userRequest = "生成两波，保留我的要求。",
                contextJson = JsonUtility.ToJson(context, true),
                intentJson = JsonConvert.SerializeObject(CandidateValidationService.CreateIntent(context)),
                candidateJson = JsonConvert.SerializeObject(new LevelData {
                    schemaVersion = 1, levelId = context.gameplay.levelId,
                    waves = Enumerable.Range(1, 2).Select(i => new LevelWaveData {
                        delaySeconds = i == 1 ? context.rules.firstWaveDelaySeconds : context.rules.subsequentWaveDelaySeconds,
                        groups = new[] { new LevelGroupData { monsterId = context.monsters[0].id, count = context.rules.GetCountBounds(i).minCount } }
                    }).ToArray()
                })
            };
        }

        void RejectCount()
        {
            var candidate = JObject.Parse(request.candidateJson);
            candidate["waves"][0]["groups"][0]["count"] = context.rules.GetCountBounds(1).maxCount + 1;
            request.candidateJson = candidate.ToString();
        }

        static void NoPrompt(RepairTask task, string status)
        {
            Assert.That(task.status, Is.EqualTo(status));
            Assert.That(task.validationReport.status, Is.EqualTo(status));
            Assert.That(task.repairPrompt, Is.Null);
            Assert.That(task.promptHash, Is.Null);
        }

        [Test]
        public void RejectedCountBuildsTaskFromFreshReportAndOriginalTexts()
        {
            RejectCount();
            var task = RepairTaskService.Build(request);
            Assert.That(task.status, Is.EqualTo("ready"));
            Assert.That(task.taskSchemaVersion, Is.EqualTo(1));
            Assert.That(task.workflowVersion, Is.EqualTo("pcg-repair-1"));
            Assert.That(task.validationReport.status, Is.EqualTo("rejected"));
            Assert.That(task.validationReport.scope, Is.EqualTo("static"));
            Assert.That(task.validationReport.issues.Single().code, Is.EqualTo("WAVE_TOTAL_OUT_OF_RANGE"));
            Assert.That(task.validationReport.candidateHash, Is.EqualTo(PcgFingerprint.Hash(request.candidateJson)));
            Assert.That(task.validationReport.intentHash, Is.EqualTo(PcgFingerprint.Hash(request.intentJson)));
            Assert.That(task.validationReport.contextHash, Is.EqualTo(context.contentHash));
            Assert.That(task.repairPrompt, Does.Contain(request.userRequest));
            Assert.That(task.repairPrompt, Does.Contain(request.candidateJson));
            Assert.That(task.repairPrompt, Does.Contain(request.intentJson));
            Assert.That(task.repairPrompt, Does.Contain(request.contextJson));
            Assert.That(task.repairPrompt, Does.Contain(CandidateValidationService.ReportJson(task.validationReport)));
            Assert.That(task.promptHash, Is.EqualTo(PcgFingerprint.Hash(task.repairPrompt)));
        }

        [Test]
        public void ValidCandidatePassesWithoutRepairPrompt()
        {
            NoPrompt(RepairTaskService.Build(request), "passed");
        }

        [Test]
        public void MalformedCandidateCanBeRepaired()
        {
            request.candidateJson = "{";
            var task = RepairTaskService.Build(request);
            Assert.That(task.status, Is.EqualTo("ready"));
            Assert.That(task.validationReport.issues.All(i => i.stage == "candidate.structure"), Is.True);
            Assert.That(task.repairPrompt, Is.Not.Null.Or.Empty);
        }

        [Test]
        public void InvalidIntentBlocksRepair()
        {
            var intent = JObject.Parse(request.intentJson);
            intent["waveCount"] = 1;
            request.intentJson = intent.ToString();
            request.candidateJson = "{";
            var task = RepairTaskService.Build(request);
            NoPrompt(task, "blocked");
            Assert.That(task.validationReport.issues.Any(i => i.code == "INTENT_WAVE_COUNT"), Is.True);
        }

        [Test]
        public void StaleContextBlocksRepair()
        {
            var changed = JsonUtility.FromJson<GenerationContext>(request.contextJson);
            changed.monsters[0].speed += 1;
            changed.contentHash = GenerationContextService.ComputeHash(changed);
            var task = RepairTaskService.Build(request, _ => changed);
            NoPrompt(task, "blocked");
            Assert.That(task.validationReport.issues.Any(i => i.code == "CONTEXT_STALE"), Is.True);
        }

        [Test]
        public void CatalogSourceFailureIsToolErrorWithoutRepair()
        {
            var task = RepairTaskService.Build(request, _ => context,
                () => throw new InvalidOperationException("模拟目录来源故障"));
            NoPrompt(task, "error");
            Assert.That(task.validationReport.issues.Single().code, Is.EqualTo("TOOL_ERROR"));
        }

        [Test]
        public void PreparingRepairPreservesEveryInputAndCreatesFreshValidation()
        {
            RejectCount();
            string before = JsonConvert.SerializeObject(request);
            var first = RepairTaskService.Build(request);
            var second = RepairTaskService.Build(request);
            Assert.That(JsonConvert.SerializeObject(request), Is.EqualTo(before));
            Assert.That(second.validationReport.validationId, Is.Not.EqualTo(first.validationReport.validationId));
            Assert.That(second.validationReport.candidateHash, Is.EqualTo(first.validationReport.candidateHash));
        }
    }
}
