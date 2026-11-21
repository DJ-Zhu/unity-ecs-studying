using System.IO;
using ArenaDemo.Editor.Pcg;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEngine;

namespace ArenaDemo.Tests
{
    public sealed class GenerationTaskTests
    {
        GenerationTaskRequest Request()
        {
            var context = GenerationContextService.Build();
            return new GenerationTaskRequest {
                userRequest = "三波，第二波才出现快速怪。",
                intentJson = File.ReadAllText(Path.Combine(Application.dataPath, "../Pcg/Examples/three-wave-intent.json")),
                contextJson = JsonUtility.ToJson(context, true)
            };
        }

        [Test]
        public void ReadyTaskPreservesActualInputsWithoutInventingCandidateValidation()
        {
            var request = Request();
            var task = GenerationTaskService.Build(request);
            Assert.That(task.status, Is.EqualTo("ready"), JsonConvert.SerializeObject(task.inputReport));
            Assert.That(task.generationPrompt, Does.Contain(request.userRequest));
            Assert.That(task.generationPrompt, Does.Contain(request.intentJson));
            Assert.That(task.generationPrompt, Does.Contain(request.contextJson));
            Assert.That(task.inputReport.scope, Is.EqualTo("inputs"));
            Assert.That(task.inputReport.candidateHash, Is.Null);
            Assert.That(task.inputReport.completedStages, Does.Not.Contain("candidate.pcg"));
            Assert.That(task.promptHash, Is.EqualTo(PcgFingerprint.Hash(task.generationPrompt)));
        }

        [Test]
        public void InvalidIntentDoesNotProduceUsableGenerationPrompt()
        {
            var request = Request();
            var intent = JObject.Parse(request.intentJson);
            intent["monsterWaveConstraints"][2]["maxShare"] = 2;
            request.intentJson = intent.ToString();
            var task = GenerationTaskService.Build(request);
            Assert.That(task.status, Is.EqualTo("blocked"));
            Assert.That(task.generationPrompt, Is.Null);
            Assert.That(task.promptHash, Is.Null);
        }

        [Test]
        public void TamperedContextCannotBeCopiedIntoGenerationTask()
        {
            var request = Request();
            var context = JObject.Parse(request.contextJson);
            context["monsters"][0]["speed"] = 999;
            request.contextJson = context.ToString();
            var task = GenerationTaskService.Build(request);
            Assert.That(task.status, Is.EqualTo("blocked"));
            Assert.That(task.generationPrompt, Is.Null);
        }

        [Test]
        public void PromptFingerprintTracksUserRequestAndPreferences()
        {
            var request = Request();
            var first = GenerationTaskService.Build(request);
            Assert.That(GenerationTaskService.Build(request).promptHash, Is.EqualTo(first.promptHash));
            request.userRequest += " 请简短说明数量选择。";
            Assert.That(GenerationTaskService.Build(request).promptHash, Is.Not.EqualTo(first.promptHash));
            var intent = JObject.Parse(request.intentJson);
            intent["preferences"] = "第二波快速怪尽量少。";
            request.intentJson = intent.ToString();
            var changed = GenerationTaskService.Build(request);
            Assert.That(changed.status, Is.EqualTo("ready"));
            Assert.That(changed.inputReport.intentHash, Is.Not.EqualTo(first.inputReport.intentHash));
        }
    }
}
