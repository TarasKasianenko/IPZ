using IPZ.Tracking;
using UnityEngine;

namespace IPZ.AirHockey
{
    public static class HandArea
    {
        const float Edge = 0.15f;
        const float Centre = 0.06f;
        const float Bottom = 0.18f;
        const float Top = 0.15f;

        public static bool IsSharedCamera(HandTrackingReceiver receiver)
        {
            var cameras = receiver.Cameras;
            return cameras == null || cameras.p2 < 0;
        }

        public static Vector2 Normalise(Vector2 point, int player, bool split)
        {
            float left = Edge, right = 1f - Edge;
            if (split)
            {
                left = player * 0.5f + Centre;
                right = (player + 1) * 0.5f - Centre;
            }
            return new Vector2(Mathf.InverseLerp(left, right, point.x), Mathf.InverseLerp(Bottom, 1f - Top, point.y));
        }

        public static Vector2 ToWorld(Vector2 point, int player, bool split, Rect area)
        {
            var n = Normalise(point, player, split);
            return new Vector2(Mathf.Lerp(area.xMin, area.xMax, n.x), Mathf.Lerp(area.yMin, area.yMax, n.y));
        }

        public static bool TryMouseWorld(Camera view, out Vector2 world)
        {
            var ray = view.ScreenPointToRay(Input.mousePosition);
            world = Vector2.zero;
            if (Mathf.Abs(ray.direction.z) < 1e-4f)
                return false;
            world = ray.GetPoint(-ray.origin.z / ray.direction.z);
            return true;
        }
    }
}
