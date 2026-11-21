using System;
using System.Linq;
using ArenaDemo.Editor.Pcg;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEngine;

namespace ArenaDemo.Tests
{
    public sealed class IntentValidationTests
    {
        GenerationContext context;
        CandidateIntent intent;
        CandidateValidationRequest request;
        [SetUp] public void SetUp()
        {
            context = GenerationContextService.Build();
            intent = CandidateValidationService.CreateIntent(context);
            intent.waveCount = 3;
            intent.monsterWaveConstraints = new[] {
                new MonsterWaveConstraint { waveIndex = 1, monsterId = 1002, maxCount = 0 },
                new MonsterWaveConstraint { waveIndex = 2, monsterId = 1002, minCount = 1, maxCount = 3 },
                new MonsterWaveConstraint { waveIndex = 3, monsterId = 1002, maxShare = .4 }
            };
            intent.monsterCountIncreases = new[] { new MonsterCountIncrease { monsterId = 1002, fromWave = 2, toWave = 3 } };
            request = new CandidateValidationRequest { contextJson = JsonUtility.ToJson(context), candidateJson = Candidate(0, 2, 12) };
        }
        string Candidate(int first, int second, int third, bool split = false)
        {
            int[] fast = { first, second, third }; int[] total = { 10, 20, 30 };
            return JsonConvert.SerializeObject(new LevelData { schemaVersion = 1, levelId = context.gameplay.levelId,
                waves = Enumerable.Range(0, 3).Select(i => new LevelWaveData { delaySeconds = i == 0 ? 5 : 15,
                    groups = new[] { new LevelGroupData { monsterId = 1001, count = total[i] - fast[i] } }
                        .Concat(fast[i] == 0 ? Array.Empty<LevelGroupData>() : split && i == 2
                            ? new[] { new LevelGroupData { monsterId = 1002, count = fast[i] / 2 }, new LevelGroupData { monsterId = 1002, count = fast[i] - fast[i] / 2 } }
                            : new[] { new LevelGroupData { monsterId = 1002, count = fast[i] } }).ToArray() }).ToArray() });
        }
        CandidateValidationReport Validate() { request.intentJson = JsonConvert.SerializeObject(intent); return CandidateValidationService.Validate(request); }
        static bool Has(CandidateValidationReport report, string code) => report.issues.Any(i => i.code == code);
        CandidateValidationReport Inputs(JObject json = null)
        {
            return CandidateValidationService.ValidateInputs(json?.ToString() ?? JsonConvert.SerializeObject(intent), request.contextJson, out _, out _);
        }
        [Test] public void ThreeWaveRequirementAndExactFortyPercentPass()
        {
            Assert.That(Validate().status, Is.EqualTo("passed"));
            intent.preferences = "节奏紧张但不要太难；这句话不能作为自动验收规则。";
            Assert.That(Validate().status, Is.EqualTo("passed"));
        }
        [TestCase(1, 2, 12, "INTENT_MONSTER_COUNT")]
        [TestCase(0, 0, 12, "INTENT_MONSTER_COUNT")]
        [TestCase(0, 2, 2, "INTENT_MONSTER_INCREASE")]
        [TestCase(0, 2, 13, "INTENT_MONSTER_SHARE")]
        public void CandidateViolationsAreRejected(int first, int second, int third, string code)
        {
            request.candidateJson = Candidate(first, second, third);
            var report = Validate(); Assert.That(report.status, Is.EqualTo("rejected")); Assert.That(Has(report, code), Is.True);
        }
        [TestCase(12, "passed")] [TestCase(13, "rejected")]
        public void DuplicateGroupsCannotBypassAggregatedShare(int count, string status)
        {
            request.candidateJson = Candidate(0, 2, count, true);
            Assert.That(Validate().status, Is.EqualTo(status));
        }
        [Test] public void DuplicateGroupsCannotBypassMaximumOrIncrease()
        {
            intent.monsterWaveConstraints[2].maxCount = 10;
            request.candidateJson = Candidate(0, 2, 12, true);
            Assert.That(Has(Validate(), "INTENT_MONSTER_COUNT"), Is.True);
            intent.monsterWaveConstraints[2].maxCount = -1;
            request.candidateJson = Candidate(0, 2, 2, true);
            Assert.That(Has(Validate(), "INTENT_MONSTER_INCREASE"), Is.True);
        }
        [Test] public void VersionOneKeepsExactlyItsFourFields()
        {
            var json = new JObject { ["schemaVersion"] = 1, ["levelId"] = context.gameplay.levelId, ["waveCount"] = 3, ["allowedMonsterIds"] = new JArray() };
            Assert.That(Inputs(json).status, Is.EqualTo("passed"));
            json["preferences"] = "";
            Assert.That(Has(Inputs(json), "INTENT_UNKNOWN_FIELD"), Is.True);
        }
        [Test] public void TemplateAndPreflightNeedNoCandidateAndKeepHashes()
        {
            intent = CandidateValidationService.CreateIntent(context);
            var report = Inputs(); Assert.That(report.status, Is.EqualTo("passed")); Assert.That(report.scope, Is.EqualTo("inputs"));
            Assert.That(report.candidateHash, Is.Null); Assert.That(report.intentHash, Is.EqualTo(CandidateValidationService.Hash(JsonConvert.SerializeObject(intent))));
            Assert.That(report.contextHash, Is.EqualTo(context.contentHash));
            Assert.That(report.completedStages, Does.Not.Contain("candidate.structure"));
        }
        [Test] public void PreflightBlocksStaleContext()
        {
            var changed = JsonUtility.FromJson<GenerationContext>(request.contextJson); changed.monsters[0].speed++;
            changed.contentHash = GenerationContextService.ComputeHash(changed);
            var report = CandidateValidationService.ValidateInputs(JsonConvert.SerializeObject(intent), request.contextJson, out _, out _, _ => changed);
            Assert.That(report.status, Is.EqualTo("blocked")); Assert.That(Has(report, "CONTEXT_STALE"), Is.True);
        }
        [TestCase("preferences")] [TestCase("monsterWaveConstraints")] [TestCase("monsterCountIncreases")]
        public void VersionTwoRequiresEveryNewField(string field)
        {
            var json = JObject.FromObject(intent); json.Remove(field); Assert.That(Inputs(json).status, Is.EqualTo("blocked"));
        }
        [TestCase("waveIndex", "0")] [TestCase("waveIndex", "4")] [TestCase("waveIndex", "\"2\"")]
        [TestCase("minCount", "-1")] [TestCase("maxCount", "-2")] [TestCase("maxShare", "1.1")]
        [TestCase("maxShare", "\"0.4\"")] [TestCase("maxShare", "NaN")] [TestCase("maxShare", "Infinity")]
        [TestCase("monsterId", "9999")]
        public void InvalidRowsBlockWithoutInspectingCandidate(string field, string value)
        {
            var json = JObject.FromObject(intent); json["monsterWaveConstraints"][1][field] = JToken.Parse(value);
            Assert.That(Inputs(json).status, Is.EqualTo("blocked"));
        }
        [Test] public void DuplicatesUnknownAndMissingRowFieldsBlock()
        {
            var json = JObject.FromObject(intent); ((JArray)json["monsterWaveConstraints"]).Add(json["monsterWaveConstraints"][0].DeepClone());
            Assert.That(Has(Inputs(json), "INTENT_CONSTRAINT_DUPLICATE"), Is.True);
            json = JObject.FromObject(intent); ((JArray)json["monsterCountIncreases"]).Add(json["monsterCountIncreases"][0].DeepClone());
            Assert.That(Has(Inputs(json), "INTENT_INCREASE_DUPLICATE"), Is.True);
            json = JObject.FromObject(intent); ((JObject)json["monsterWaveConstraints"][0]).Remove("maxShare");
            Assert.That(Inputs(json).status, Is.EqualTo("blocked"));
            json = JObject.FromObject(intent); json["monsterCountIncreases"][0]["expression"] = "anything";
            Assert.That(Has(Inputs(json), "INTENT_UNKNOWN_FIELD"), Is.True);
        }
        [Test] public void UnspecifiedWaveCountAndImpossibleBoundsBlock()
        {
            intent.waveCount = 0; Assert.That(Has(Inputs(), "INTENT_WAVE_COUNT_REQUIRED"), Is.True); intent.waveCount = 3;
            intent.monsterWaveConstraints[2].minCount = 37;
            Assert.That(Has(Inputs(), "INTENT_CONSTRAINT_IMPOSSIBLE"), Is.True);
            intent.monsterWaveConstraints[2].minCount = 0; intent.monsterWaveConstraints[2].maxCount = 2;
            intent.monsterWaveConstraints[1].minCount = 2;
            Assert.That(Has(Inputs(), "INTENT_CONSTRAINT_IMPOSSIBLE"), Is.True);
        }
        [Test] public void SoleAllowedMonsterCannotHaveShareBelowOne()
        {
            intent.allowedMonsterIds = new[] { 1002 };
            intent.monsterWaveConstraints = new[] { new MonsterWaveConstraint { monsterId = 1002, waveIndex = 3, maxShare = .4 } };
            intent.monsterCountIncreases = Array.Empty<MonsterCountIncrease>();
            Assert.That(Has(Inputs(), "INTENT_CONSTRAINT_IMPOSSIBLE"), Is.True);
        }

        [Test] public void InvalidAllowedIdsKeepOriginalJsonArrayIndex()
        {
            var json = JObject.FromObject(intent); json["allowedMonsterIds"] = new JArray("wrong", 99999);
            var report = Inputs(json);
            Assert.That(report.status, Is.EqualTo("blocked"));
            Assert.That(report.issues.Any(i => i.code == "INTENT_MONSTER_UNKNOWN" && i.path == "/allowedMonsterIds/1"), Is.True);
        }

        [Test] public void ConstraintsRespectAllowedSubsetAndIncreaseDirection()
        {
            intent.allowedMonsterIds = new[] { 1001 }; Assert.That(Has(Inputs(), "INTENT_MONSTER_NOT_ALLOWED"), Is.True);
            intent.allowedMonsterIds = Array.Empty<int>(); intent.monsterCountIncreases[0].toWave = 2;
            Assert.That(Has(Inputs(), "INTENT_INCREASE_ORDER"), Is.True);
        }
    }
}
