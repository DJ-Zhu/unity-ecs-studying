using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ArenaDemo.Editor
{
    public static class ArenaSceneSetup
    {
        public const string ScenePath = "Assets/ArenaDemo/Scenes/ArenaDemo.unity";
        public const string ConfigPath = "Assets/ArenaDemo/Config/DefaultLevel.asset";

        [MenuItem("Arena Demo/Open Playable Scene")]
        public static void Open()
        {
            if (EditorApplication.isPlaying) return;
            if (!File.Exists(ScenePath)) Create();
            else if (EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) EditorSceneManager.OpenScene(ScenePath);
        }

        public static void Create()
        {
            if (File.Exists(ScenePath)) throw new System.InvalidOperationException("试玩场景已存在，请直接打开。");
            Directory.CreateDirectory("Assets/ArenaDemo/Scenes");
            Directory.CreateDirectory("Assets/ArenaDemo/Config");
            Directory.CreateDirectory("Assets/ArenaDemo/Materials");
            AssetDatabase.Refresh();
            var config = AssetDatabase.LoadAssetAtPath<LevelConfig>(ConfigPath);
            if (config == null)
            {
                config = ScriptableObject.CreateInstance<LevelConfig>();
                AssetDatabase.CreateAsset(config, ConfigPath);
            }
            // Additive 创建，不丢弃用户原场景尚未保存的内容。
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
            SceneManager.SetActiveScene(scene);
            var groundMaterial = Material("Ground", new Color(0.065f, 0.14f, 0.17f), false);
            var gridMaterial = Material("Grid", new Color(0.12f, 0.24f, 0.28f), true);
            var boundaryMaterial = Material("Boundary", new Color(0.26f, 0.57f, 0.62f), true);
            var baseMaterial = Material("Base", new Color(0.2f, 0.82f, 0.82f), false);
            var enemyMaterial = Material("Enemy", new Color(1f, 0.4f, 0.29f), false);
            var circleMaterial = Material("Circle", new Color(0.35f, 1f, 0.72f), true);
            float half = config.arenaSize * 0.5f;
            Primitive("Arena floor (50 x 50)", PrimitiveType.Cube, new Vector3(0, -0.3f, 0), new Vector3(config.arenaSize, 0.6f, config.arenaSize), groundMaterial);
            var grid = new GameObject("5 metre grid");
            for (float p = -half + 5; p < half; p += 5)
            {
                Line("Grid X", new[] { new Vector3(-half, 0.015f, p), new Vector3(half, 0.015f, p) }, gridMaterial, 0.035f, false).transform.SetParent(grid.transform);
                Line("Grid Z", new[] { new Vector3(p, 0.015f, -half), new Vector3(p, 0.015f, half) }, gridMaterial, 0.035f, false).transform.SetParent(grid.transform);
            }
            Line("Arena boundary", new[] { new Vector3(-half, 0.025f, -half), new Vector3(half, 0.025f, -half), new Vector3(half, 0.025f, half), new Vector3(-half, 0.025f, half) }, boundaryMaterial, 0.14f, true);
            var home = Primitive("Base", PrimitiveType.Cube, new Vector3(0, 1.5f, 0), Vector3.one * 3, baseMaterial);
            Primitive("Base top marker", PrimitiveType.Cube, new Vector3(0, 3.02f, 0), new Vector3(1.3f, 0.04f, 1.3f), circleMaterial);
            var camera = new GameObject("Main Camera").AddComponent<Camera>();
            camera.tag = "MainCamera";
            camera.transform.rotation = Quaternion.Euler(75, 0, 0);
            camera.transform.position = -camera.transform.forward * 65;
            camera.orthographic = true;
            camera.orthographicSize = half + 1.5f;
            camera.nearClipPlane = 0.1f;
            camera.farClipPlane = 150;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(0.025f, 0.045f, 0.07f);
            camera.gameObject.AddComponent<AudioListener>();
            var light = new GameObject("Sun").AddComponent<Light>();
            light.type = LightType.Directional;
            light.transform.rotation = Quaternion.Euler(55, -30, 0);
            light.intensity = 1.5f;
            light.shadows = LightShadows.Soft;
            RenderSettings.ambientLight = new Color(0.6f, 0.65f, 0.7f);
            var root = new GameObject("Arena Demo");
            var bootstrap = root.AddComponent<ArenaBootstrap>();
            bootstrap.config = config;
            bootstrap.arenaCamera = camera;
            var view = root.GetComponent<ArenaView>();
            view.enemyMaterial = enemyMaterial;
            view.circleMaterial = circleMaterial;
            view.baseRenderer = home.GetComponent<Renderer>();
            view.circleLine = Line("Player circle (radius 5)", new[] { Vector3.zero, Vector3.right }, circleMaterial, 0.14f, true);
            view.circleLine.enabled = false;
            EditorSceneManager.SaveScene(scene, ScenePath);
            // 保留原有构建场景，只将试玩放到第一位。
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) }
                .Concat(EditorBuildSettings.scenes.Where(s => s.path != ScenePath)).ToArray();
            AssetDatabase.SaveAssets();
            Debug.Log("Arena Demo created: " + ScenePath);
        }

        static Material Material(string name, Color color, bool unlit)
        {
            string path = $"Assets/ArenaDemo/Materials/{name}.mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material != null) return material;
            material = new Material(Shader.Find(unlit ? "Universal Render Pipeline/Unlit" : "Universal Render Pipeline/Lit"));
            material.SetColor("_BaseColor", color);
            AssetDatabase.CreateAsset(material, path);
            return material;
        }

        static GameObject Primitive(string name, PrimitiveType type, Vector3 position, Vector3 scale, Material material)
        {
            var go = GameObject.CreatePrimitive(type);
            go.name = name;
            go.transform.position = position;
            go.transform.localScale = scale;
            go.GetComponent<Renderer>().sharedMaterial = material;
            Object.DestroyImmediate(go.GetComponent<Collider>());
            return go;
        }

        static LineRenderer Line(string name, Vector3[] points, Material material, float width, bool loop)
        {
            var line = new GameObject(name).AddComponent<LineRenderer>();
            line.positionCount = points.Length;
            line.SetPositions(points);
            line.sharedMaterial = material;
            line.startWidth = line.endWidth = width;
            line.loop = loop;
            line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            line.receiveShadows = false;
            return line;
        }
    }
}
