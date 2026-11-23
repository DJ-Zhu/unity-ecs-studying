using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace ArenaDemo.Editor.Pcg
{
    // SessionState 把候选 JSON 快照保留到进入 Play Mode 后，供场景启动时读取。
    [InitializeOnLoad]
    public static class CandidatePlaySession
    {
        const string Prefix = "ArenaDemo.Pcg.CandidatePlay.";
        const string OwnedKey = Prefix + "Owned";
        const string JsonKey = Prefix + "Json";
        const string PathKey = Prefix + "Path";
        const string PreviousSceneKey = Prefix + "PreviousStartScene";

        static CandidatePlaySession()
        {
            ArenaBootstrap.ResolveInitialContent -= ResolveContent;
            ArenaBootstrap.ResolveInitialContent += ResolveContent;
            EditorApplication.playModeStateChanged += OnPlayModeChanged;
            EditorApplication.update += CheckCanceledStart;
            EditorApplication.quitting += ClearSession;
        }

        [MenuItem("Arena Demo/PCG/试玩候选关卡")]
        public static void Open()
        {
            string path = EditorUtility.OpenFilePanel(
                "选择候选关卡 JSON",
                Path.Combine(Directory.GetCurrentDirectory(), "Pcg"),
                "json");

            if (string.IsNullOrEmpty(path))
                return;

            try
            {
                StartFromFile(path);
            }
            catch (Exception e)
            {
                EditorUtility.DisplayDialog("无法试玩候选关卡", e.Message, "确定");
            }
        }

        [MenuItem("Arena Demo/PCG/试玩候选关卡", true)]
        static bool CanOpen() => !EditorApplication.isPlayingOrWillChangePlaymode && !EditorApplication.isCompiling;

        // 菜单和编辑器验收共用此入口，候选通过运行时兼容性检查后才进入 Play Mode。
        public static void StartFromFile(string candidatePath)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling)
                throw new InvalidOperationException("请先退出运行模式并等待编译完成。");

            if (string.IsNullOrWhiteSpace(candidatePath))
                throw new ArgumentException("请选择候选 JSON 文件。", nameof(candidatePath));

            string path = Path.GetFullPath(candidatePath);
            if (!string.Equals(Path.GetExtension(path), ".json", StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException("候选文件必须为 .json。", nameof(candidatePath));

            // 后续验证和试玩使用同一份文件快照。
            string json = File.ReadAllText(path);
            var startScene = AssetDatabase.LoadAssetAtPath<SceneAsset>(ArenaSceneSetup.ScenePath);
            if (startScene == null)
                throw new InvalidOperationException("缺少 ArenaDemo 场景：" + ArenaSceneSetup.ScenePath);

            // 在预览场景中读取已保存的配置，避免替换用户当前打开的场景。
            var preview = EditorSceneManager.OpenPreviewScene(ArenaSceneSetup.ScenePath);
            try
            {
                var bootstraps = preview.GetRootGameObjects()
                    .SelectMany(root => root.GetComponentsInChildren<ArenaBootstrap>(true))
                    .ToArray();

                if (bootstraps.Length != 1)
                    throw new InvalidOperationException("ArenaDemo 场景必须包含唯一的 ArenaBootstrap。");

                BuildContent(json, bootstraps[0].config);
            }
            finally
            {
                EditorSceneManager.ClosePreviewScene(preview);
            }

            // 验证通过后才记录会话和原启动场景，再请求进入运行模式。
            ClearSession();
            SessionState.SetString(PreviousSceneKey, AssetDatabase.GetAssetPath(EditorSceneManager.playModeStartScene));
            SessionState.SetString(JsonKey, json);
            SessionState.SetString(PathKey, path);
            SessionState.SetBool(OwnedKey, true);

            try
            {
                EditorSceneManager.playModeStartScene = startScene;
                EditorApplication.isPlaying = true;
            }
            catch
            {
                ClearSession();
                throw;
            }
        }

        static ArenaContent BuildContent(string json, LevelConfig config)
        {
            if (config == null)
                throw new InvalidOperationException("ArenaDemo 场景未绑定 LevelConfig。");

            config.Validate();

            // 候选提供波次，当前导表提供怪物定义，场景配置提供关卡 ID 和场地大小。
            return ArenaContent.FromLevel(
                ArenaContent.LoadTables(),
                LevelJson.Parse(json, config.levelId),
                config.levelId,
                config.arenaSize * .5f);
        }

        static ArenaContent ResolveContent(ArenaBootstrap bootstrap)
        {
            if (!SessionState.GetBool(OwnedKey, false) || bootstrap.gameObject.scene.path != ArenaSceneSetup.ScenePath)
                return null;

            string json = SessionState.GetString(JsonKey, "");
            if (string.IsNullOrEmpty(json))
                return null;

            // 快照只交给 ArenaBootstrap 一次。之后由它保存本局内容，供重开使用。
            string path = SessionState.GetString(PathKey, "");
            SessionState.EraseString(JsonKey);
            SessionState.EraseString(PathKey);

            try
            {
                var content = BuildContent(json, bootstrap.config);
                Debug.Log("正在试玩候选关卡：" + path + "（本次运行使用文件快照）");
                return content;
            }
            catch
            {
                EditorApplication.delayCall += StopFailedStart;
                throw;
            }
        }

        static void StopFailedStart()
        {
            if (EditorApplication.isPlaying)
                EditorApplication.isPlaying = false;
        }

        static void OnPlayModeChanged(PlayModeStateChange state)
        {
            if (state == PlayModeStateChange.ExitingPlayMode || state == PlayModeStateChange.EnteredEditMode)
                ClearSession();
        }

        static void CheckCanceledStart()
        {
            if (SessionState.GetBool(OwnedKey, false) && !EditorApplication.isPlayingOrWillChangePlaymode)
                ClearSession();
        }

        // 结束、取消或启动失败时恢复原启动场景，并清理本次会话数据。
        static void ClearSession()
        {
            if (SessionState.GetBool(OwnedKey, false))
            {
                string previous = SessionState.GetString(PreviousSceneKey, "");
                EditorSceneManager.playModeStartScene = string.IsNullOrEmpty(previous) ? null : AssetDatabase.LoadAssetAtPath<SceneAsset>(previous);
            }

            SessionState.EraseBool(OwnedKey);
            SessionState.EraseString(JsonKey);
            SessionState.EraseString(PathKey);
            SessionState.EraseString(PreviousSceneKey);
        }
    }
}
