using Unity.Mathematics;
using UnityEngine;

namespace ArenaDemo
{
    public static class ArenaPointer
    {
        // 场外与界面两侧不造成伤害；半径不会因为摄像机缩放而变化。
        public static bool TryProject(Camera camera, Vector2 screenPosition, float halfSize, out float2 center)
        {
            center = default;
            if (!camera.pixelRect.Contains(screenPosition)) return false;
            var ray = camera.ScreenPointToRay(screenPosition);
            if (!new Plane(Vector3.up, Vector3.zero).Raycast(ray, out float distance)) return false;
            var hit = ray.GetPoint(distance);
            if (Mathf.Abs(hit.x) > halfSize || Mathf.Abs(hit.z) > halfSize) return false;
            center = new float2(hit.x, hit.z);
            return true;
        }
    }
}
