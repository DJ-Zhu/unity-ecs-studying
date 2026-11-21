using System;
using System.IO;
using System.Linq;
using ArenaDemo.Editor.Pcg;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEngine;

namespace ArenaDemo.Tests
{
    public sealed class RepairRunTests
    {
        string root;
        GenerationContext context;
        RepairTaskRequest request;
        string valid;
        RepairRunService service;

        [SetUp]
        public void SetUp()
        {
            root = Path.Combine(Path.GetTempPath(), "ArenaRepairTests-" + Guid.NewGuid().ToString("N"));
            context = GenerationContextService.Build();
            valid = JsonConvert.SerializeObject(new LevelData {
                schemaVersion = 1, levelId = context.gameplay.levelId,
                waves = Enumerable.Range(1, 2).Select(i => new LevelWaveData {
                    delaySeconds = i == 1 ? context.rules.firstWaveDelaySeconds : context.rules.subsequentWaveDelaySeconds,
                    groups = new[] { new LevelGroupData { monsterId = context.monsters[0].id, count = context.rules.GetCountBounds(i).minCount } }
                }).ToArray()
            });
            request = new RepairTaskRequest { userRequest = "原始要求", candidateJson = valid,
                intentJson = JsonConvert.SerializeObject(CandidateValidationService.CreateIntent(context)),
                contextJson = JsonUtility.ToJson(context, true) };
            service = new RepairRunService(root);
        }

        [TearDown]
        public void TearDown() { if (Directory.Exists(root)) Directory.Delete(root, true); }

        string Invalid(int extra)
        {
            var json = JObject.Parse(valid);
            json["waves"][0]["groups"][0]["count"] = context.rules.GetCountBounds(1).maxCount + extra;
            return json.ToString();
        }

        RepairRunSummary StartInvalid()
        {
            request.candidateJson = Invalid(1);
            return service.Start(request);
        }

        RepairRunSummary Submit(RepairRunSummary state, string candidate)
            => service.Submit(new RepairRunSubmitRequest { runId = state.runId,
                expectedAttempt = state.attemptsUsed + 1, candidateJson = candidate, changeSummary = "调整候选" });

        [Test]
        public void InitialPassUsesNoRepairAndCannotBeRevived()
        {
            var state = service.Start(request);
            Assert.That(state.status, Is.EqualTo("passed"));
            Assert.That(state.attemptsUsed, Is.Zero);
            string summary = File.ReadAllText(Path.Combine(root, state.runId, "summary.json"));
            Assert.Throws<InvalidOperationException>(() => Submit(state, Invalid(1)));
            Assert.That(File.ReadAllText(Path.Combine(root, state.runId, "summary.json")), Is.EqualTo(summary));
        }

        [Test]
        public void FirstRepairPassesAndArchivesOriginalInputs()
        {
            request.candidateJson = Invalid(1);
            string before = JsonConvert.SerializeObject(request);
            var state = service.Start(request);
            state = Submit(state, valid);
            Assert.That(state.status, Is.EqualTo("passed"));
            Assert.That(state.attemptsUsed, Is.EqualTo(1));
            Assert.That(JsonConvert.SerializeObject(request), Is.EqualTo(before));
            Assert.That(File.ReadAllText(Path.Combine(root, state.runId, "request.json")), Is.EqualTo(JsonConvert.SerializeObject(request, Formatting.Indented)));
            Assert.That(File.ReadAllText(Path.Combine(root, state.runId, "attempt-00", "candidate.json")), Is.EqualTo(request.candidateJson));
            Assert.That(File.Exists(Path.Combine(root, state.runId, "attempt-01", "report.json")), Is.True);
        }

        [Test]
        public void TwoDistinctRejectedRepairsStopAtLimit()
        {
            var state = Submit(StartInvalid(), Invalid(2));
            Assert.That(state.status, Is.EqualTo("ready"));
            Assert.That(state.attemptsUsed, Is.EqualTo(1));
            Assert.That(state.nextTask.repairPrompt, Does.Contain("expectedAttempt=2"));
            state = Submit(state, Invalid(3));
            Assert.That(state.status, Is.EqualTo("stopped"));
            Assert.That(state.stopReason, Is.EqualTo("attempt_limit"));
            Assert.That(state.currentReport.status, Is.EqualTo("rejected"));
            Assert.That(state.nextTask, Is.Null);
            Assert.Throws<InvalidOperationException>(() => Submit(state, valid));
        }

        [Test]
        public void FormattingAndObjectPropertyOrderRepeatStops()
        {
            var state = StartInvalid();
            var original = JObject.Parse(request.candidateJson);
            var reordered = new JObject(original.Properties().Reverse().Select(p => new JProperty(p.Name, p.Value.DeepClone())));
            state = Submit(state, reordered.ToString(Formatting.None));
            Assert.That(state.stopReason, Is.EqualTo("repeated_candidate"));
            Assert.That(state.attemptsUsed, Is.EqualTo(1));
        }

        [Test]
        public void RepeatOfAnyHistoricalCandidateTakesPriorityOverLimit()
        {
            var state = Submit(StartInvalid(), Invalid(2));
            state = Submit(state, request.candidateJson);
            Assert.That(state.stopReason, Is.EqualTo("repeated_candidate"));
            Assert.That(state.attemptsUsed, Is.EqualTo(2));
        }

        [Test]
        public void MalformedCandidateUsesRawRepeatAndOldSubmissionDoesNotConsumeAttempt()
        {
            request.candidateJson = "{";
            var state = service.Start(request);
            Assert.Throws<InvalidOperationException>(() => service.Submit(new RepairRunSubmitRequest {
                runId = state.runId, expectedAttempt = 0, candidateJson = valid }));
            Assert.That(service.Get(state.runId).attemptsUsed, Is.Zero);
            Assert.That(Submit(state, "{").stopReason, Is.EqualTo("repeated_candidate"));
        }

        [Test]
        public void InvalidIntentAndStaleContextBlockWithoutPrompt()
        {
            request.intentJson = "{}";
            var state = service.Start(request);
            Assert.That(state.status, Is.EqualTo("blocked"));
            Assert.That(state.nextTask, Is.Null);
            Assert.Throws<InvalidOperationException>(() => Submit(state, valid));
            request.intentJson = JsonConvert.SerializeObject(CandidateValidationService.CreateIntent(context));
            var changed = JsonUtility.FromJson<GenerationContext>(request.contextJson);
            changed.monsters[0].speed += 1;
            changed.contentHash = GenerationContextService.ComputeHash(changed);
            state = new RepairRunService(root, _ => changed).Start(request);
            Assert.That(state.status, Is.EqualTo("blocked"));
            Assert.That(state.currentReport.issues.Any(i => i.code == "CONTEXT_STALE"), Is.True);
        }

        [Test]
        public void CatalogFailureEndsWithActualToolError()
        {
            var state = new RepairRunService(root, _ => context,
                () => throw new InvalidOperationException("模拟来源故障")).Start(request);
            Assert.That(state.status, Is.EqualTo("error"));
            Assert.That(state.currentReport.issues.Any(i => i.code == "TOOL_ERROR"), Is.True);
            Assert.That(state.nextTask, Is.Null);
        }

        [Test]
        public void ContextBecomingStaleDuringRepairEndsRun()
        {
            GenerationContext live = context;
            service = new RepairRunService(root, _ => live);
            var state = StartInvalid();
            live = JsonUtility.FromJson<GenerationContext>(request.contextJson);
            live.monsters[0].speed += 1;
            live.contentHash = GenerationContextService.ComputeHash(live);
            state = Submit(state, valid);
            Assert.That(state.status, Is.EqualTo("blocked"));
            Assert.That(state.attemptsUsed, Is.EqualTo(1));
            Assert.That(state.nextTask, Is.Null);
        }

        [Test]
        public void ExistingAttemptIsNeverOverwrittenOrReportedAsPassed()
        {
            var state = StartInvalid();
            var path = Path.Combine(root, state.runId, "attempt-01");
            Directory.CreateDirectory(path);
            File.WriteAllText(Path.Combine(path, "sentinel"), "keep");
            Assert.Throws<IOException>(() => Submit(state, valid));
            Assert.Throws<IOException>(() => service.Get(state.runId));
            Assert.That(File.ReadAllText(Path.Combine(path, "sentinel")), Is.EqualTo("keep"));
        }
        [Test]
        public void SecondRepairPassingTakesPriorityOverBudget()
        {
            var state = Submit(StartInvalid(), Invalid(2));
            state = Submit(state, valid);
            Assert.That(state.status, Is.EqualTo("passed"));
            Assert.That(state.attemptsUsed, Is.EqualTo(2));
            Assert.That(state.stopReason, Is.Null);
            Assert.That(state.currentReport.candidateHash, Is.EqualTo(PcgFingerprint.Hash(valid)));
        }

        [Test]
        public void UnsupportedOrMismatchedSummaryIsRejected()
        {
            var state = StartInvalid();
            string path = Path.Combine(root, state.runId, "summary.json");
            var json = JObject.Parse(File.ReadAllText(path));
            json["runSchemaVersion"] = 9;
            File.WriteAllText(path, json.ToString());
            Assert.Throws<InvalidDataException>(() => service.Get(state.runId));
            json["runSchemaVersion"] = 1;
            json["runId"] = Guid.NewGuid().ToString("N");
            File.WriteAllText(path, json.ToString());
            Assert.Throws<InvalidDataException>(() => service.Get(state.runId));
        }
        [TestCase("../escape")]
        [TestCase("0123456789012345678901234567890A")]
        [TestCase("")]
        public void InvalidRunIdIsRejected(string id)
        {
            Assert.Throws<ArgumentException>(() => service.Get(id));
            Assert.Throws<ArgumentException>(() => service.Submit(new RepairRunSubmitRequest { runId = id }));
        }
    }
}
