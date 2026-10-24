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
        readonly Dictionary<Entity, Renderer> enemies = new();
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
                if (!enemies.TryGetValue(entity, out var renderer))
                {
                    var visual = GameObject.CreatePrimitive(PrimitiveType.Capsule);
                    visual.name = $"Enemy {arena.Manager.GetComponentData<EnemyType>(entity).Id} view {entity.Index}";
                    visual.transform.SetParent(transform, false);
                    visual.transform.localScale = new Vector3(0.9f, 0.6f, 0.9f) * appearance.Scale;
                    Destroy(visual.GetComponent<Collider>());
                    renderer = visual.GetComponent<Renderer>();
                    renderer.sharedMaterial = enemyMaterial;
                    enemies.Add(entity, renderer);
                }
                var position = arena.Manager.GetComponentData<LocalTransform>(entity).Position;
                renderer.transform.position = position;
                var health = arena.Manager.GetComponentData<Health>(entity);
                var circle = arena.Circle;
                bool hit = circle.Active && math.distancesq(position.xz, circle.Center) <= circle.Radius * circle.Radius;
                var fullColor = new Color(appearance.Color.x, appearance.Color.y, appearance.Color.z);
                var color = Color.Lerp(fullColor * 0.45f, fullColor, health.Current / health.Maximum);
                properties.SetColor(BaseColor, hit ? new Color(1f, 0.85f, 0.48f) : color);
                renderer.SetPropertyBlock(properties);
            }
            removed.Clear();
            foreach (var pair in enemies)
                if (!arena.Manager.Exists(pair.Key)) removed.Add(pair.Key);
            foreach (var entity in removed)
            {
                Destroy(enemies[entity].gameObject);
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

        public void ClearEnemies()
        {
            foreach (var renderer in enemies.Values)
            {
                renderer.gameObject.SetActive(false);
                Destroy(renderer.gameObject);
            }
            enemies.Clear();
            if (circleLine != null) circleLine.enabled = false;
        }
    }
}
