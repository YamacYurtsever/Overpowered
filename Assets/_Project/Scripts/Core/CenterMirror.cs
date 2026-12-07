using System.Collections.Generic;
using UnityEngine;

namespace Overpowered
{
    /// <summary>
    /// The solid block in the middle of the map. It is not a WallBlock, so nothing can break it. It is also a mirror:
    /// cards, bubbles and verses bounce off it instead of stopping, and keep their shooter, so a bounced shot can
    /// hurt whoever fired it. Melee does not bounce.
    /// </summary>
    [RequireComponent(typeof(BoxCollider2D))]
    public class CenterMirror : MonoBehaviour
    {
        public static readonly List<CenterMirror> All = new List<CenterMirror>();

        [SerializeField] private Sprite flash;

        private BoxCollider2D box;

        public Bounds Bounds => box.bounds;

        private void Awake() => box = GetComponent<BoxCollider2D>();
        private void OnEnable() => All.Add(this);
        private void OnDisable() => All.Remove(this);

        public static bool IsMirror(Collider2D c) => c != null && c.GetComponent<CenterMirror>() != null;

        /// <summary>Which way a point on or near the block is facing: the side it is closest to.</summary>
        public Vector2 NormalAt(Vector2 p)
        {
            var b = box.bounds;
            Vector2 d = p - (Vector2)b.center;
            return Mathf.Abs(d.x) / b.extents.x > Mathf.Abs(d.y) / b.extents.y
                ? new Vector2(Mathf.Sign(d.x), 0f)
                : new Vector2(0f, Mathf.Sign(d.y));
        }

        /// <summary>A small flash and a ping where something bounced (every machine does this on its own).</summary>
        public static void BounceFx(Vector2 at)
        {
            AudioManager.Play("deflect", at, 0.35f, 1.5f, 0.1f);
            var m = All.Count > 0 ? All[0] : null;
            if (m == null || m.flash == null) return;
            var go = new GameObject("Mirror Flash", typeof(SpriteRenderer));
            go.transform.SetParent(SceneContainers.Fx, false);
            go.transform.position = at;
            var sr = go.GetComponent<SpriteRenderer>();
            sr.sprite = m.flash;
            sr.color = new Color(1f, 0.95f, 0.75f, 0.9f);
            sr.sortingOrder = 8;
            go.AddComponent<FadeAway>().Begin(0.3f, 0.9f, 0.18f);
        }

        /// <summary>Moves a point out of the block (grown by `radius`) through the side it is closest to. Mountains use it.</summary>
        public static Vector2 PushOut(Vector2 p, float radius)
        {
            foreach (var m in All)
            {
                var b = m.Bounds;
                float toLeft = p.x - (b.min.x - radius), toRight = (b.max.x + radius) - p.x;
                float toBottom = p.y - (b.min.y - radius), toTop = (b.max.y + radius) - p.y;
                if (toLeft <= 0f || toRight <= 0f || toBottom <= 0f || toTop <= 0f) continue; // not touching it
                float best = Mathf.Min(Mathf.Min(toLeft, toRight), Mathf.Min(toBottom, toTop));
                if (best == toLeft) p.x = b.min.x - radius - 0.01f;
                else if (best == toRight) p.x = b.max.x + radius + 0.01f;
                else if (best == toBottom) p.y = b.min.y - radius - 0.01f;
                else p.y = b.max.y + radius + 0.01f;
            }
            return p;
        }
    }
}
