using System;
using System.Linq;
using ArenaDemo.Editor.Pcg;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEngine;

namespace ArenaDemo.Tests
{
    public sealed class CandidateValidationTests
    {
        GenerationContext context;
        CandidateValidationRequest request;

        [SetUp]
        public void SetUp()
        {
            context = GenerationContextService.Build();
            request = new CandidateValidationRequest {
                contextJson = JsonUtility.ToJson(context, true),
                intentJson = JsonConvert.SerializeObject(CandidateValidationService.CreateIntent(context)),
                candidateJson = Candidate(2)
            };
        }

        string Candidate(int count)
        {
            var rules = new WaveGenerationRules();
            return JsonConvert.SerializeObject(new LevelData {
                schemaVersion = 1, levelId = context.gameplay.levelId,
                waves = Enumerable.Range(1, count).Select(i => new LevelWaveData {
                    delaySeconds = i == 1 ? 5 : 15,
                    groups = new[] { new LevelGroupData { monsterId = context.monsters[0].id, count = rules.GetCountBounds(i).minCount } }
                }).ToArray()
            });
        }

        CandidateValidationReport Validate() => CandidateValidationService.Validate(request);
        JObject CandidateObject() => JObject.Parse(request.candidateJson);
        void CandidateObject(JObject value) { request.candidateJson = value.ToString(); }
        void Intent(string name, object value)
        {
            var obj = JObject.Parse(request.intentJson); obj[name] = JToken.FromObject(value); request.intentJson = obj.ToString();
        }
        static bool Has(CandidateValidationReport report, string code) => report.issues.Any(i => i.code == code);

        [TestCase(2)] [TestCase(5)]
        public void ValidCandidatePasses(int waves)
        {
            request.candidateJson = Candidate(waves);
            var report = Validate();
            Assert.That(report.status, Is.EqualTo("passed"), CandidateValidationService.ReportJson(report));
            Assert.That(report.scope, Is.EqualTo("static"));
            Assert.That(report.completedStages, Does.Contain("candidate.pcg"));
        }

        [TestCase("{")]
        [TestCase("null")]
        [TestCase("[]")]
        public void BadRootIsRejectedWithoutBusinessCascade(string json)
        {
            request.candidateJson = json;
            var report = Validate();
            Assert.That(report.status, Is.EqualTo("rejected"));
            Assert.That(report.issues.All(i => i.stage == "candidate.structure"), Is.True);
            Assert.That(report.completedStages, Does.Not.Contain("candidate.pcg"));
        }

        [Test]
        public void MissingTypeNullAndOverflowAreCollectedWithoutDefaultValueErrors()
        {
            request.candidateJson = "{\"schemaVersion\":\"1\",\"waves\":[{\"delaySeconds\":null,\"groups\":[{\"monsterId\":999999999999999999999999999999999,\"count\":\"10\"}]}]}";
            var report = Validate();
            Assert.That(report.status, Is.EqualTo("rejected"));
            Assert.That(report.issues.Count, Is.EqualTo(5));
            Assert.That(Has(report, "INTEGER_RANGE"), Is.True);
            Assert.That(report.issues.All(i => i.stage == "candidate.structure"), Is.True);
            Assert.That(Has(report, "WAVE_TOTAL_OUT_OF_RANGE"), Is.False);
        }

        [Test]
        public void RuntimeChecksCollectIndependentIssuesAndRetainThrowingApi()
        {
            var obj = CandidateObject(); obj["schemaVersion"] = 2; obj["levelId"] = -2;
            obj["waves"][0]["delaySeconds"] = -1; obj["waves"][0]["groups"][0]["count"] = 0;
            CandidateObject(obj);
            var report = Validate();
            Assert.That(report.status, Is.EqualTo("rejected"));
            Assert.That(report.issues.Count, Is.EqualTo(4));
            Assert.Throws<ArgumentException>(() => LevelJson.Parse(request.candidateJson, context.gameplay.levelId));
        }

        [TestCase(120, "passed")] [TestCase(121, "rejected")]
        public void FourthWaveCapHasExactBoundary(int count, string status)
        {
            request.candidateJson = Candidate(5);
            var obj = CandidateObject(); obj["waves"][3]["groups"][0]["count"] = count; CandidateObject(obj);
            var report = Validate();
            Assert.That(report.status, Is.EqualTo(status));
            Assert.That(Has(report, "WAVE_TOTAL_OUT_OF_RANGE"), Is.EqualTo(count == 121));
        }

        [Test]
        public void CountIssueContainsTypedActualAndBounds()
        {
            var obj = CandidateObject(); obj["waves"][1]["groups"][0]["count"] = 45; CandidateObject(obj);
            var issue = Validate().issues.Single();
            Assert.That(issue.code, Is.EqualTo("WAVE_TOTAL_OUT_OF_RANGE"));
            Assert.That(issue.path, Is.EqualTo("/waves/1/groups"));
            Assert.That(issue.actual.Type, Is.EqualTo(JTokenType.Integer));
            Assert.That(issue.actual.Value<int>(), Is.EqualTo(45));
            Assert.That(issue.expected["min"].Value<int>(), Is.EqualTo(20));
            Assert.That(issue.expected["max"].Value<int>(), Is.EqualTo(40));
            var wire = JObject.Parse(CandidateValidationService.ReportJson(Validate()));
            Assert.That(wire["issues"][0]["expected"]["max"].Type, Is.EqualTo(JTokenType.Integer));
        }

        [Test]
        public void AllowedIdsArePermissionRatherThanRequiredPresence()
        {
            Intent("allowedMonsterIds", context.monsters.Select(m => m.id).ToArray());
            Assert.That(Validate().status, Is.EqualTo("passed"));
            Intent("allowedMonsterIds", new[] { context.monsters[1].id });
            Assert.That(Has(Validate(), "MONSTER_NOT_ALLOWED"), Is.True);
            var obj = CandidateObject(); obj["waves"][0]["groups"][0]["monsterId"] = 987654; CandidateObject(obj);
            var report = Validate();
            Assert.That(Has(report, "MONSTER_UNKNOWN"), Is.True);
            Assert.That(report.issues.Count(i => i.path == "/waves/0/groups/0/monsterId"), Is.EqualTo(1));
        }

        [Test]
        public void InvalidIntentBlocksAndDoesNotInspectCandidate()
        {
            Intent("allowedMonsterIds", new[] { 987654 }); request.candidateJson = "{";
            var report = Validate();
            Assert.That(report.status, Is.EqualTo("blocked"));
            Assert.That(Has(report, "INTENT_MONSTER_UNKNOWN"), Is.True);
            Assert.That(Has(report, "JSON_INVALID"), Is.False);
        }

        [TestCase(1)] [TestCase(6)]
        public void IntentWaveCountMustBeZeroOrSupportedRange(int waveCount)
        {
            Intent("waveCount", waveCount);
            Assert.That(Has(Validate(), "INTENT_WAVE_COUNT"), Is.True);
            Assert.That(Validate().status, Is.EqualTo("blocked"));
        }

        [Test]
        public void ExactIntentWaveCountIsEnforced()
        {
            Intent("waveCount", 3);
            Assert.That(Has(Validate(), "INTENT_WAVE_MISMATCH"), Is.True);
            request.candidateJson = Candidate(3);
            Assert.That(Validate().status, Is.EqualTo("passed"));
        }

        [Test]
        public void IndependentBusinessErrorsAreCollected()
        {
            var obj = CandidateObject();
            obj["waves"][0]["delaySeconds"] = 0;
            obj["waves"][1]["delaySeconds"] = 16;
            obj["waves"][1]["groups"][0]["count"] = 45;
            obj["waves"][0]["groups"][0]["monsterId"] = 987654;
            CandidateObject(obj);
            var report = Validate();
            Assert.That(report.status, Is.EqualTo("rejected"));
            Assert.That(report.issues.Count, Is.EqualTo(4));
            Assert.That(report.issues.Count(i => i.code == "PCG_DELAY"), Is.EqualTo(2));
        }

        [TestCase("[]")]
        [TestCase("[{\"delaySeconds\":5,\"groups\":[]}]")]
        public void EmptyArraysAreRejected(string waves)
        {
            var obj = CandidateObject(); obj["waves"] = JArray.Parse(waves); CandidateObject(obj);
            Assert.That(Validate().status, Is.EqualTo("rejected"));
        }

        [Test]
        public void RuntimeDoesNotInheritPcgCountOrTimeRules()
        {
            request.candidateJson = Candidate(1);
            var obj = CandidateObject(); obj["waves"][0]["delaySeconds"] = 1; obj["waves"][0]["groups"][0]["count"] = 121; CandidateObject(obj);
            Assert.DoesNotThrow(() => LevelJson.Parse(request.candidateJson, context.gameplay.levelId));
            Assert.That(Validate().status, Is.EqualTo("rejected"));
        }

        [Test]
        public void FingerprintsAreStableTextHashesAndValidationDoesNotMutateInput()
        {
            string candidate = request.candidateJson, intent = request.intentJson, snapshot = request.contextJson;
            var first = Validate(); var second = Validate();
            Assert.That(first.candidateHash, Is.EqualTo(second.candidateHash));
            Assert.That(first.intentHash, Is.EqualTo(second.intentHash));
            Assert.That(first.contextHash, Is.EqualTo(context.contentHash));
            Assert.That(CandidateValidationService.Hash("abc"), Is.EqualTo("ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad"));
            Assert.That(request.candidateJson, Is.EqualTo(candidate)); Assert.That(request.intentJson, Is.EqualTo(intent)); Assert.That(request.contextJson, Is.EqualTo(snapshot));
            request.candidateJson += " "; request.intentJson += "\n";
            var spaced = Validate(); Assert.That(spaced.status, Is.EqualTo("passed"));
            Assert.That(spaced.candidateHash, Is.Not.EqualTo(first.candidateHash)); Assert.That(spaced.intentHash, Is.Not.EqualTo(first.intentHash));
        }

        [Test]
        public void StaleContextIsBlockedAgainstRegeneratedSource()
        {
            var changed = JsonUtility.FromJson<GenerationContext>(request.contextJson);
            changed.monsters[0].speed += 1;
            changed.contentHash = GenerationContextService.ComputeHash(changed);
            var report = CandidateValidationService.Validate(request, _ => changed);
            Assert.That(report.status, Is.EqualTo("blocked")); Assert.That(Has(report, "CONTEXT_STALE"), Is.True);
            Assert.That(report.currentContextHash, Is.EqualTo(changed.contentHash));
        }

        [Test]
        public void TamperedContextRulesAndUnknownFieldsAreNotTrusted()
        {
            var obj = JObject.Parse(request.contextJson); obj["rules"]["absoluteMaxPerWave"] = 999;
            request.contextJson = obj.ToString(); Assert.That(Has(Validate(), "CONTEXT_HASH"), Is.True);
            obj = JObject.Parse(JsonUtility.ToJson(context)); obj["rules"]["ignoreCounts"] = true;
            request.contextJson = obj.ToString(); Assert.That(Has(Validate(), "CONTEXT_INVALID"), Is.True);
            obj = JObject.Parse(JsonUtility.ToJson(context)); obj.Remove("request");
            request.contextJson = obj.ToString(); Assert.That(Validate().status, Is.EqualTo("blocked"));
        }

        [Test]
        public void RehashedTamperedRulesStillCannotBecomeAuthoritative()
        {
            context.rules.absoluteMaxPerWave = 999; context.contentHash = GenerationContextService.ComputeHash(context);
            request.contextJson = JsonUtility.ToJson(context);
            var report = Validate(); Assert.That(report.status, Is.EqualTo("blocked")); Assert.That(Has(report, "CONTEXT_STALE"), Is.True);
        }

        [Test]
        public void ContextRoundTripsThroughNewtonsoftWireSerialization()
        {
            request.contextJson = JsonConvert.SerializeObject(context);
            Assert.That(Validate().status, Is.EqualTo("passed"), CandidateValidationService.ReportJson(Validate()));
        }

        [Test]
        public void ToolFailuresAreErrorsWithNoInventedCurrentHashOrCandidateChecks()
        {
            var report = CandidateValidationService.Validate(request, _ => throw new InvalidOperationException("模拟目录故障"));
            Assert.That(report.status, Is.EqualTo("error")); Assert.That(report.currentContextHash, Is.Null.Or.Empty);
            Assert.That(Has(report, "TOOL_ERROR"), Is.True); Assert.That(report.completedStages, Does.Not.Contain("candidate.runtime"));
        }

        [TestCase("speed", "CATALOG_STATS")]
        [TestCase("color", "CATALOG_COLOR")]
        public void InvalidCatalogCannotPassThroughProjectedContext(string field, string code)
        {
            // 使用内存副本，不能污染正式怪物资源。颜色不在生成上下文投影中，也必须被检查。
            var json = Luban.SimpleJSON.JSON.Parse(Resources.Load<TextAsset>("ArenaTables/tbmonster").text);
            if (field == "speed") json[0][field] = -1;
            else json[0][field] = "invalid";
            var tables = new ConfigData.Tables(_ => json);
            var report = CandidateValidationService.Validate(request, _ => context, () => tables);
            Assert.That(report.status, Is.EqualTo("error"));
            Assert.That(Has(report, code), Is.True);
            Assert.That(report.completedStages, Does.Not.Contain("candidate.pcg"));
            Assert.Throws<ArgumentException>(() => ArenaContent.FromLevel(tables, LevelJson.Load(1), 1, 25));
        }

        [Test]
        public void NumericParsingDoesNotDependOnCurrentCulture()
        {
            var previous = System.Globalization.CultureInfo.CurrentCulture;
            try
            {
                System.Globalization.CultureInfo.CurrentCulture = new System.Globalization.CultureInfo("fr-FR");
                var obj = CandidateObject(); obj["waves"][0]["delaySeconds"] = 5.25; CandidateObject(obj);
                Assert.That(LevelJson.Parse(request.candidateJson, context.gameplay.levelId).waves[0].delaySeconds, Is.EqualTo(5.25f));
                var report = Validate();
                Assert.That(report.status, Is.EqualTo("rejected"));
                Assert.That(report.issues.Single().code, Is.EqualTo("PCG_DELAY"));
            }
            finally { System.Globalization.CultureInfo.CurrentCulture = previous; }
        }

        [Test]
        public void UnknownFieldsAreRejectedWithEscapedJsonPointers()
        {
            var obj = CandidateObject(); obj["waves"][0]["extra/~"] = true; CandidateObject(obj);
            var issue = Validate().issues.Single();
            Assert.That(issue.code, Is.EqualTo("FIELD_UNKNOWN"));
            Assert.That(issue.path, Is.EqualTo("/waves/0/extra~1~0"));
            Intent("extra/~", true);
            issue = Validate().issues.Single();
            Assert.That(issue.code, Is.EqualTo("INTENT_UNKNOWN_FIELD"));
            Assert.That(issue.path, Is.EqualTo("/extra~1~0"));
        }

        [TestCase(9)] [TestCase(11)]
        public void FirstWaveMustContainExactlyTenEnemies(int count)
        {
            var obj = CandidateObject(); obj["waves"][0]["groups"][0]["count"] = count; CandidateObject(obj);
            Assert.That(Validate().issues.Single().code, Is.EqualTo("WAVE_TOTAL_OUT_OF_RANGE"));
        }

        [Test]
        public void MonsterOutsideFilteredContextIsDistinctFromUnknownMonster()
        {
            var omittedId = context.monsters[0].id;
            context = GenerationContextService.Build(new GenerationContextRequest { monsterNameContains = context.monsters[1].name });
            Assert.That(context.monsters.Any(m => m.id == omittedId), Is.False);
            request.contextJson = JsonUtility.ToJson(context);
            var report = Validate();
            Assert.That(report.status, Is.EqualTo("rejected"));
            Assert.That(Has(report, "MONSTER_OUTSIDE_CONTEXT"), Is.True);
            Assert.That(Has(report, "MONSTER_UNKNOWN"), Is.False);
        }
    }
}
