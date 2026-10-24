using System.Collections;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace ArenaDemo.Tests
{
    // 真实场景、真实 PlayerLoop 与 Input System。只输入鼠标/按键，不修改玩法实体。
    public sealed class ArenaPlayTests
    {
        Mouse mouse;
        Keyboard keyboard;
        float oldScale;
        bool oldBackground;
        InputSettings.BackgroundBehavior oldInputBackground;
#if UNITY_EDITOR
        InputSettings.EditorInputBehaviorInPlayMode oldEditorInput;
#endif
        readonly List<string> evidence = new();
        string folder;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            oldScale = Time.timeScale;
            oldBackground = Application.runInBackground;
            oldInputBackground = InputSystem.settings.backgroundBehavior;
            Application.runInBackground = true;
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
#if UNITY_EDITOR
            oldEditorInput = InputSystem.settings.editorInputBehaviorInPlayMode;
            // CLI 运行时 Game View 可能不持有焦点；测试设备仍须送进玩家循环。
            InputSystem.settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
#endif
            Time.timeScale = 3;
            mouse = InputSystem.AddDevice<Mouse>("ArenaTestMouse");
            keyboard = InputSystem.AddDevice<Keyboard>("ArenaTestKeyboard");
            folder = Path.Combine(Application.dataPath, "../Logs/ArenaValidation");
            Directory.CreateDirectory(folder);
            yield return SceneManager.LoadSceneAsync("ArenaDemo");
            yield return null;
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            Time.timeScale = oldScale;
            Application.runInBackground = oldBackground;
            InputSystem.settings.backgroundBehavior = oldInputBackground;
#if UNITY_EDITOR
            InputSystem.settings.editorInputBehaviorInPlayMode = oldEditorInput;
#endif
            if (mouse != null && mouse.added) InputSystem.RemoveDevice(mouse);
            if (keyboard != null && keyboard.added) InputSystem.RemoveDevice(keyboard);
            if (folder != null) File.WriteAllLines(Path.Combine(folder, "play-evidence.txt"), evidence);
            yield return null;
        }

        void Move(Vector2 point) => InputSystem.QueueStateEvent(mouse, new MouseState { position = point });
        void Record(ArenaBootstrap arena, string label)
        {
            evidence.Add($"{label}: t={arena.State.Elapsed:F4}, waves={arena.State.NextWave}, spawned={arena.State.Spawned}, alive={arena.EnemyCount}, killed={arena.State.Killed}, base={arena.BaseHealth.Current:F2}, phase={arena.State.Phase}, screen={Screen.width}x{Screen.height}");
        }
        void Capture(string name) => ScreenCapture.CaptureScreenshot(Path.Combine(folder, name + ".png"));

        [UnityTest]
        public IEnumerator RealSceneInputWavesVictoryRestartAndDefeat()
        {
            var arena = Object.FindAnyObjectByType<ArenaBootstrap>();
            Assert.That(arena, Is.Not.Null); Assert.That(arena.Ready, Is.True);
            Assert.That(arena.config.arenaSize, Is.EqualTo(50));
            Assert.That(arena.config.circleRadius, Is.EqualTo(5));
            var content = ArenaContent.Load(arena.config);
            Assert.That(content.Waves[0].Count, Is.EqualTo(10));
            Assert.That(content.Waves[0].Delay, Is.EqualTo(5));
            Assert.That(content.Waves[1].Count, Is.EqualTo(40));
            Assert.That(content.Waves[1].Delay, Is.EqualTo(15));
            Vector2 offCenter = arena.arenaCamera.WorldToScreenPoint(new Vector3(12, 0, -8));
            for (int i = 0; i < 4; i++) { Move(offCenter); yield return null; }
            Assert.That(arena.Circle.Active, Is.True);
            Assert.That(arena.Circle.Center.x, Is.EqualTo(12).Within(0.01));
            Assert.That(arena.Circle.Center.y, Is.EqualTo(-8).Within(0.01));
            evidence.Add("Input System screen-to-ground round-trip (12,-8): PASS");
            Vector2 center = arena.arenaCamera.WorldToScreenPoint(Vector3.zero);
            int observedWaves = 0;
            bool sawGap = false, capturedSecond = false;
            float deadline = Time.realtimeSinceStartup + 50;
            while (arena.State.Phase == MatchPhase.Playing && Time.realtimeSinceStartup < deadline)
            {
                Move(center);
                var state = arena.State;
                if (state.NextWave > observedWaves)
                {
                    observedWaves = state.NextWave;
                    double expected = observedWaves == 1 ? 5 : 20;
                    Assert.That(state.Elapsed, Is.InRange(expected - 0.0001, expected + 0.4));
                    Assert.That(state.Spawned, Is.EqualTo(observedWaves == 1 ? 10 : 50));
                    Record(arena, "wave " + observedWaves);
                    if (observedWaves == 1) Capture("wave-1");
                }
                if (state.NextWave == 1 && state.Killed == 10)
                {
                    Assert.That(state.Phase, Is.EqualTo(MatchPhase.Playing));
                    sawGap = true;
                }
                if (!capturedSecond && state.Elapsed >= 22 && state.NextWave == 2)
                {
                    Capture("wave-2"); capturedSecond = true;
                }
                yield return null;
            }
            Assert.That(arena.State.Phase, Is.EqualTo(MatchPhase.Won));
            Assert.That(arena.State.Killed, Is.EqualTo(50));
            Assert.That(arena.EnemyCount, Is.Zero);
            Assert.That(arena.BaseHealth.Current, Is.GreaterThan(0));
            yield return null;
            Assert.That(arena.GetComponent<ArenaView>().VisibleEnemies, Is.Zero);
            Record(arena, "victory");
            evidence.Add("Observed empty gap before second wave: " + sawGap + " (depends on travel distances)");
            Capture("victory");
            yield return null;

            // R 使用与玩家相同的输入路径，而非直接调用重置方法。
            keyboard.MakeCurrent();
            InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.R));
            Move(new Vector2(-20, -20));
            // 等待真实输入消费，避免假定测试协程与动态输入更新只隔一帧。
            deadline = Time.realtimeSinceStartup + 2;
            while (arena.State.Phase == MatchPhase.Won && Time.realtimeSinceStartup < deadline)
                yield return null;
            InputSystem.QueueStateEvent(keyboard, new KeyboardState());
            yield return null;
            Assert.That(arena.State.Phase, Is.EqualTo(MatchPhase.Playing));
            Assert.That(arena.State.Elapsed, Is.LessThan(1));
            Assert.That(arena.State.Spawned, Is.Zero);
            Assert.That(arena.State.Killed, Is.Zero);
            Assert.That(arena.BaseHealth.Current, Is.EqualTo(arena.config.baseHealth));
            Assert.That(arena.Circle.Active, Is.False);
            Record(arena, "R restart after victory");
            Capture("restart");

            bool attacked = false;
            deadline = Time.realtimeSinceStartup + 50;
            while (arena.State.Phase == MatchPhase.Playing && Time.realtimeSinceStartup < deadline)
            {
                Move(new Vector2(-20, -20));
                if (arena.BaseHealth.Current < arena.config.baseHealth) attacked = true;
                yield return null;
            }
            Assert.That(attacked, Is.True);
            Assert.That(arena.State.Phase, Is.EqualTo(MatchPhase.Lost));
            Assert.That(arena.BaseHealth.Current, Is.Zero);
            Assert.That(arena.State.Spawned, Is.EqualTo(50));
            Record(arena, "defeat without attacking"); Capture("defeat");
            double frozen = arena.State.Elapsed;
            for (int i = 0; i < 4; i++) yield return null;
            Assert.That(arena.State.Elapsed, Is.EqualTo(frozen));
            arena.RestartMatch(); // HUD 按钮调用的同一公开入口。
            Assert.That(arena.State.Elapsed, Is.Zero);
            Assert.That(arena.State.Phase, Is.EqualTo(MatchPhase.Playing));
            Assert.That(arena.EnemyCount, Is.Zero);
            Assert.That(arena.GetComponent<ArenaView>().VisibleEnemies, Is.Zero);
            Record(arena, "HUD restart entry after defeat");
            evidence.Add("PASS: real-scene victory, defeat, R input, restart, display cleanup, terminal freeze");
        }
    }
}
