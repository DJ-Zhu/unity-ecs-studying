using System;
using System.Reflection;
using UnityEditor;
using UnityEngine;

namespace ArenaDemo.Editor.Pcg
{
    public sealed class GenerationContextWindow : EditorWindow
    {
        [SerializeField] GenerationContextRequest request = new GenerationContextRequest();
        [SerializeField] string resultJson = "";
        [SerializeField] string error = "";
        Vector2 scroll;
        SerializedObject windowObject;

        [MenuItem("Arena Demo/PCG/查看生成上下文")]
        public static void Open()
        {
            var window = GetWindow<GenerationContextWindow>("生成上下文");
            window.minSize = new Vector2(560, 400);
            window.Show();
        }

        void OnEnable()
        {
            request ??= new GenerationContextRequest();
            windowObject = new SerializedObject(this);
        }

        void OnDisable()
        {
            windowObject?.Dispose();
            windowObject = null;
        }

        void OnGUI()
        {
            EditorGUILayout.HelpBox("读取当前已导出的配置。修改 Excel 后请先导表；本窗口不会生成或修改关卡。", MessageType.Info);
            windowObject.Update();
            EditorGUI.BeginChangeCheck();
            // 自动绘制共享参数的所有子字段，新增参数不需要再手写一份 TextField。
            DrawRequestFields(windowObject.FindProperty(nameof(request)));
            bool changed = EditorGUI.EndChangeCheck();
            windowObject.ApplyModifiedProperties();
            // 参数变化后清除旧结果，避免复制与当前筛选不对应的数据。
            if (changed) { resultJson = ""; error = ""; }

            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("获取生成上下文")) Generate();
            using (new EditorGUI.DisabledScope(string.IsNullOrEmpty(resultJson)))
                if (GUILayout.Button("复制 JSON")) EditorGUIUtility.systemCopyBuffer = resultJson;
            EditorGUILayout.EndHorizontal();

            if (!string.IsNullOrEmpty(error)) EditorGUILayout.HelpBox(error, MessageType.Error);
            scroll = EditorGUILayout.BeginScrollView(scroll);
            // 可选中、复制；编辑文本不会改动实际返回结果。
            EditorGUILayout.TextArea(resultJson, GUILayout.ExpandHeight(true));
            EditorGUILayout.EndScrollView();
        }

        internal static void DrawRequestFields(SerializedProperty requestProperty)
        {
            EditorGUILayout.LabelField("输入参数", EditorStyles.boldLabel);
            var property = requestProperty.Copy();
            var end = property.GetEndProperty();
            bool enterChildren = true;
            while (property.NextVisible(enterChildren) && !SerializedProperty.EqualContents(property, end))
            {
                enterChildren = false;
                // 普通字符串字段的默认绘制不采用 InspectorName，因此这里只补标签；
                // 输入控件及子字段仍由 PropertyField 按字段类型生成。
                var field = typeof(GenerationContextRequest).GetField(property.name);
                string label = field?.GetCustomAttribute<InspectorNameAttribute>()?.displayName ?? property.displayName;
                EditorGUILayout.PropertyField(property, new GUIContent(label, property.tooltip), true);
            }
        }

        void Generate()
        {
            try
            {
                resultJson = JsonUtility.ToJson(PcgCommands.GetGenerationContext(request), true);
                error = "";
            }
            catch (Exception exception)
            {
                resultJson = "";
                error = exception.Message;
            }
        }
    }
}
