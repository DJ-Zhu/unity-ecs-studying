using System;
using System.IO;
using Newtonsoft.Json;
using UnityEditor;
using UnityEngine;

namespace ArenaDemo.Editor.Pcg
{
    public sealed class CandidateValidationWindow : EditorWindow
    {
        [SerializeField] CandidateValidationRequest request = new CandidateValidationRequest();
        [SerializeField] GenerationContextRequest contextRequest = new GenerationContextRequest();
        [SerializeField] string reportJson = "";
        [SerializeField] string error = "";
        [SerializeField] string contextFeedback = "";
        Vector2 scroll;
        readonly Vector2[] inputScroll = new Vector2[3];
        Vector2 reportScroll;
        SerializedObject serialized;

        [MenuItem("Arena Demo/PCG/校验候选关卡")]
        public static void Open()
        {
            var window = GetWindow<CandidateValidationWindow>("校验候选关卡");
            window.minSize = new Vector2(620, 520);
            window.Show();
        }

        void OnEnable()
        {
            request ??= new CandidateValidationRequest();
            contextRequest ??= new GenerationContextRequest();
            serialized = new SerializedObject(this);
        }
        void OnDisable() { serialized?.Dispose(); serialized = null; }
        void ClearOutput() { reportJson = ""; error = ""; }

        void OnGUI()
        {
            EditorGUILayout.HelpBox("仅作静态校验，不证明实际难度。每次校验保存三份原始输入和报告到 Pcg/ValidationRuns。输入变化会清除旧报告。", MessageType.Info);
            scroll = EditorGUILayout.BeginScrollView(scroll);
            serialized.Update();
            EditorGUI.BeginChangeCheck();
            GenerationContextWindow.DrawRequestFields(serialized.FindProperty(nameof(contextRequest)));
            bool contextChanged = EditorGUI.EndChangeCheck();
            serialized.ApplyModifiedProperties();
            if (contextChanged) { ClearOutput(); contextFeedback = ""; }
            if (GUILayout.Button("获取当前上下文与 Intent 模板"))
                GenerateContextAndIntent();
            EditorGUILayout.HelpBox("此按钮填充下方“生成意图 JSON”和“生成上下文 JSON”。候选关卡请另行读取或粘贴。", MessageType.None);
            if (!string.IsNullOrEmpty(contextFeedback)) EditorGUILayout.HelpBox(contextFeedback, MessageType.Info);
            if (!string.IsNullOrEmpty(error)) EditorGUILayout.HelpBox(error, MessageType.Error);
            EditorGUILayout.HelpBox("Intent：waveCount=0 允许选择 2～5 波；空 allowedMonsterIds 允许全部目录怪物；非空表示允许使用，不要求全部出现。", MessageType.None);
            DrawInput("候选关卡 JSON", ref request.candidateJson, 0);
            DrawInput("生成意图 JSON", ref request.intentJson, 1);
            DrawInput("生成上下文 JSON", ref request.contextJson, 2);
            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("校验并保存快照"))
            {
                ClearOutput();
                reportJson = CandidateValidationService.ReportJson(PcgCommands.ValidateCandidate(request));
            }
            using (new EditorGUI.DisabledScope(string.IsNullOrEmpty(reportJson)))
                if (GUILayout.Button("复制校验报告")) EditorGUIUtility.systemCopyBuffer = reportJson;
            EditorGUILayout.EndHorizontal();
            EditorGUILayout.LabelField("本次校验报告", EditorStyles.boldLabel);
            // 输出可选中复制；编辑显示不会改写已保存的报告。
            reportScroll = EditorGUILayout.BeginScrollView(reportScroll, GUILayout.Height(180));
            EditorGUILayout.TextArea(reportJson, GUILayout.ExpandHeight(true));
            EditorGUILayout.EndScrollView();
            EditorGUILayout.EndScrollView();
        }

        void GenerateContextAndIntent()
        {
            ClearOutput();
            contextFeedback = "";
            try
            {
                var context = PcgCommands.GetGenerationContext(contextRequest);
                string contextJson = JsonUtility.ToJson(context, true);
                string intentJson = JsonConvert.SerializeObject(CandidateValidationService.CreateIntent(context), Formatting.Indented);
                bool unchanged = request.contextJson == contextJson && request.intentJson == intentJson;
                request.contextJson = contextJson;
                request.intentJson = intentJson;
                contextFeedback = $"已获取 {context.monsters.Length} 种怪物的上下文，并填入 Intent 模板。" +
                    (unchanged ? "内容与上次相同。" : "请查看下方两个 JSON 输入框。");
                ShowNotification(new GUIContent("上下文与 Intent 模板已获取"));
            }
            catch (Exception e)
            {
                // 获取失败时移除旧模板，避免误以为它对应当前参数。
                request.contextJson = "";
                request.intentJson = "";
                error = "获取失败：" + e.Message;
                ShowNotification(new GUIContent("获取失败，请查看按钮下方提示"));
            }
            Repaint();
        }

        void DrawInput(string label, ref string value, int index)
        {
            EditorGUILayout.BeginHorizontal();
            EditorGUILayout.LabelField(label, EditorStyles.boldLabel);
            if (GUILayout.Button("读取 JSON 文件", GUILayout.Width(120)))
            {
                string path = EditorUtility.OpenFilePanel(label, "", "json");
                if (!string.IsNullOrEmpty(path))
                {
                    ClearOutput();
                    try { value = File.ReadAllText(path); }
                    catch (Exception e) { error = "读取文件失败：" + e.Message; }
                }
            }
            EditorGUILayout.EndHorizontal();
            inputScroll[index] = EditorGUILayout.BeginScrollView(inputScroll[index], GUILayout.Height(95));
            EditorGUI.BeginChangeCheck();
            GUI.SetNextControlName("pcg-input-" + index);
            value = EditorGUILayout.TextArea(value ?? "", GUILayout.ExpandHeight(true));
            if (EditorGUI.EndChangeCheck()) ClearOutput();
            EditorGUILayout.EndScrollView();
        }
    }
}
