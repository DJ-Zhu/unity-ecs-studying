using System.Collections.Generic;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;
using UnityEngine;

namespace ArenaDemo
{
    // GameObject 仅是实体的外观，不保存玩法血量或执行移动/攻击。
    public sealed class ArenaView : MonoBehaviour
    {
        public Material enemyMaterial, circleMaterial;
        public Renderer baseRenderer;
        public LineRenderer circleLine;
        readonly Dictionary<Entity, (Renderer Body, Renderer BarBackground, Renderer BarFill)> enemies = new();
        readonly List<Entity> removed = new();
        MaterialPropertyBlock properties;
        ArenaBootstrap arena;
        static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
        public int VisibleEnemies => enemies.Count;

        public void Initialize(ArenaBootstrap owner)
        {
            arena = owner;
            properties = new MaterialPropertyBlock();
            circleLine.positionCount = 96;
            circleLine.loop = true;
            circleLine.useWorldSpace = false;
            circleLine.sharedMaterial = circleMaterial;
            for (int i = 0; i < circleLine.positionCount; i++)
            {
                float angle = i * Mathf.PI * 2 / circleLine.positionCount;
                circleLine.SetPosition(i, new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle)) * arena.config.circleRadius);
            }
        }

        public void Synchronize()
        {
            using var entities = arena.Enemies.ToEntityArray(Allocator.Temp);
            foreach (var entity in entities)
            {
                var appearance = arena.Manager.GetComponentData<EnemyAppearance>(entity);
                bool canSummon = arena.Manager.HasComponent<SummonState>(entity);
                if (!enemies.TryGetValue(entity, out var enemy))
                {
                    var visual = GameObject.CreatePrimitive(PrimitiveType.Capsule);
                    visual.name = $"Enemy {arena.Manager.GetComponentData<EnemyType>(entity).Id} view {entity.Index}";
                    visual.transform.SetParent(transform, false);
                    visual.transform.localScale = new Vector3(0.9f, 0.6f, 0.9f) * appearance.Scale;
                    Destroy(visual.GetComponent<Collider>());
                    var body = visual.GetComponent<Renderer>();
                    body.sharedMaterial = enemyMaterial;
                    enemy = (body, null, null);
                    if (canSummon)
                    {
                        var background = CreateBarPiece("Summon cast background", body.transform);
                        background.transform.localScale = new Vector3(2.4f, 0.38f, 0.08f);
                        enemy = (body, background, CreateBarPiece("Summon cast fill", background.transform));
                    }
                    enemies.Add(entity, enemy);
                }
                var position = arena.Manager.GetComponentData<LocalTransform>(entity).Position;
                enemy.Body.transform.position = position;
                var health = arena.Manager.GetComponentData<Health>(entity);
                var circle = arena.Circle;
                bool hit = circle.Contains(position.xz);
                var fullColor = new Color(appearance.Color.x, appearance.Color.y, appearance.Color.z);
                var color = Color.Lerp(fullColor * 0.45f, fullColor, health.Current / health.Maximum);
                color = hit ? new Color(1f, 0.85f, 0.48f) : color;
                if (canSummon)
                {
                    var summon = arena.Manager.GetComponentData<SummonState>(entity);
                    var skill = arena.Manager.GetComponentData<SummonSkillConfig>(entity);
                    bool stunned = summon.Phase == SummonPhase.Stunned;
                    if (stunned) color = new Color(0.35f, 0.65f, 1f);
                    // 橙色填充显示读条进度，蓝色整条表示打断后的眩晕。
                    UpdateSummonBar(enemy.BarBackground, enemy.BarFill, position, summon, skill);
                }
                SetColor(enemy.Body, color);
            }
            removed.Clear();
            foreach (var pair in enemies)
                if (!arena.Manager.Exists(pair.Key)) removed.Add(pair.Key);
            foreach (var entity in removed)
            {
                Destroy(enemies[entity].Body.gameObject);
                enemies.Remove(entity);
            }
            var player = arena.Circle;
            circleLine.enabled = player.Active;
            circleLine.transform.position = new Vector3(player.Center.x, 0.07f, player.Center.y);
            properties.SetColor(BaseColor, Color.Lerp(new Color(0.6f, 0.18f, 0.2f), new Color(0.2f, 0.82f, 0.82f), arena.BaseHealth.Current / arena.BaseHealth.Maximum));
            baseRenderer.SetPropertyBlock(properties);
            // 固定俯视角；宽屏两侧留给 UI，窄窗口仍完整显示场地。
            arena.arenaCamera.orthographicSize = Mathf.Max(arena.config.arenaSize * 0.5f + 1.5f,
                (arena.config.arenaSize * 0.5f + 1.5f) / arena.arenaCamera.aspect);
        }

        Renderer CreateBarPiece(string objectName, Transform parent)
        {
            var piece = GameObject.CreatePrimitive(PrimitiveType.Cube);
            piece.name = objectName;
            piece.transform.SetParent(parent, false);
            Destroy(piece.GetComponent<Collider>());
            var renderer = piece.GetComponent<Renderer>();
            renderer.sharedMaterial = enemyMaterial;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            return renderer;
        }

        void UpdateSummonBar(Renderer background, Renderer fill, Vector3 position, SummonState summon, SummonSkillConfig skill)
        {
            bool stunned = summon.Phase == SummonPhase.Stunned;
            bool casting = summon.Phase == SummonPhase.Casting;
            background.gameObject.SetActive(casting || stunned);
            if (!casting && !stunned) return;

            // 面向镜头并沿屏幕向上偏移，俯视时也能看见胶囊旁的状态。
            var cameraTransform = arena.arenaCamera.transform;
            background.transform.SetPositionAndRotation(position + cameraTransform.up * 1.6f, cameraTransform.rotation);
            float progress = stunned ? 1f : Mathf.Clamp01(summon.CastElapsed / skill.CastDuration);
            fill.enabled = progress > 0;
            fill.transform.localScale = new Vector3(progress * 0.92f, 0.68f, 0.5f);
            fill.transform.localPosition = new Vector3((progress - 1f) * 0.46f, 0f, -0.65f);
            SetColor(background, new Color(0.10f, 0.13f, 0.18f));
            SetColor(fill, stunned ? new Color(0.35f, 0.65f, 1f) : new Color(1f, 0.62f, 0.15f));
        }

        void SetColor(Renderer renderer, Color color)
        {
            properties.SetColor(BaseColor, color);
            renderer.SetPropertyBlock(properties);
        }

        public void ClearEnemies()
        {
            foreach (var enemy in enemies.Values)
            {
                enemy.Body.gameObject.SetActive(false);
                Destroy(enemy.Body.gameObject);
            }
            enemies.Clear();
            if (circleLine != null) circleLine.enabled = false;
        }
    }
}
