using UnityEngine;

namespace ArenaDemo
{
    // 小型试玩用 IMGUI，避免引入 UI 框架。所有数值只读 ECS。
    public sealed class ArenaHud : MonoBehaviour
    {
        ArenaBootstrap arena;
        Font font;
        GUIStyle body, title, big, button;
        void Awake()
        {
            arena = GetComponent<ArenaBootstrap>();
            font = Font.CreateDynamicFontFromOSFont(new[] { "Microsoft YaHei", "Noto Sans CJK SC", "Arial" }, 24);
        }
        void OnDestroy() { if (font != null) Destroy(font); }

        void OnGUI()
        {
            if (!arena.Ready) return;
            if (body == null)
            {
                body = new GUIStyle(GUI.skin.label) { font = font, fontSize = 22, wordWrap = true };
                body.normal.textColor = new Color(0.8f, 0.87f, 0.9f);
                title = new GUIStyle(body) { fontSize = 32, fontStyle = FontStyle.Bold };
                big = new GUIStyle(title) { fontSize = 46 };
                button = new GUIStyle(GUI.skin.button) { font = font, fontSize = 24 };
            }
            var oldMatrix = GUI.matrix;
            var oldColor = GUI.color;
            GUI.matrix = Matrix4x4.TRS(Vector3.zero, Quaternion.identity, new Vector3(Screen.width / 1920f, Screen.height / 1080f, 1));
            var state = arena.State;
            var health = arena.BaseHealth;
            Panel(new Rect(30, 44, 352, 470));
            GUI.Label(new Rect(54, 65, 310, 50), "圆域 · 守卫基地", title);
            GUI.Label(new Rect(54, 126, 290, 42), "基地血量", body);
            GUI.Label(new Rect(54, 162, 300, 64), $"{Mathf.CeilToInt(health.Current)} / {health.Maximum:0}", big);
            GUI.color = new Color(0.12f, 0.22f, 0.28f);
            GUI.DrawTexture(new Rect(54, 239, 304, 10), Texture2D.whiteTexture);
            GUI.color = new Color(0.25f, 0.84f, 0.74f);
            GUI.DrawTexture(new Rect(54, 239, 304 * health.Current / health.Maximum, 10), Texture2D.whiteTexture);
            GUI.color = Color.white;
            GUI.Label(new Rect(54, 275, 300, 40), $"波次   {state.NextWave} / {state.TotalWaves}", title);
            GUI.Label(new Rect(54, 328, 300, 40), $"存活 {arena.EnemyCount}    已消灭 {state.Killed}", body);
            string next = state.NextWave < state.TotalWaves
                ? $"下一波：{Mathf.Max(0, (float)(state.NextSpawnTime - state.Elapsed)):0.0} 秒"
                : "全部波次已生成";
            GUI.Label(new Rect(54, 384, 300, 40), next, body);
            GUI.Label(new Rect(54, 438, 300, 40), $"对局时间  {state.Elapsed:0.0} 秒", body);

            Panel(new Rect(1538, 44, 352, 392));
            GUI.Label(new Rect(1562, 65, 310, 50), "移动鼠标即可攻击", title);
            GUI.Label(new Rect(1562, 132, 300, 220),
                $"圆圈半径 {arena.config.circleRadius:0.#} 米\n每秒伤害 {arena.config.circleDamagePerSecond:0.#}\n\n怪物中心进入圆内就受伤。\n守住中央基地，清空两波。\n\n鼠标移出场地时停止攻击。", body);
            GUI.Label(new Rect(1562, 382, 300, 40), "无需点击 · R 键重新开始", body);
            Panel(new Rect(1538, 465, 352, 212));
            string status = state.Phase == MatchPhase.Won ? "胜利" : state.Phase == MatchPhase.Lost ? "失败" : "守卫中";
            GUI.Label(new Rect(1562, 480, 300, 70), status, big);
            GUI.Label(new Rect(1562, 558, 300, 90), state.Phase == MatchPhase.Won ? "两波敌人已全部消灭。" :
                state.Phase == MatchPhase.Lost ? "基地已被摧毁，再试一次。" : "第二波会按时到来。\n留意基地周围的敌人。", body);
            if (GUI.Button(new Rect(1538, 715, 352, 65), "重新开始  [R]", button)) arena.RestartMatch();
            GUI.Label(new Rect(1542, 810, 348, 80), $"种子 {arena.config.seed}\n重开会复现相同出生位置", body);
            GUI.color = oldColor;
            GUI.matrix = oldMatrix;
        }

        static void Panel(Rect rect)
        {
            GUI.color = new Color(0.035f, 0.075f, 0.105f, 0.96f);
            GUI.DrawTexture(rect, Texture2D.whiteTexture);
            GUI.color = Color.white;
        }
    }
}
