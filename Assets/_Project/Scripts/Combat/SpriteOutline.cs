using UnityEngine;

namespace Overpowered
{
    /// <summary>
    /// A flat-colored outline around a sprite: copies of the sprite, nudged a little in each direction and drawn
    /// behind it as solid color. With `follow`, the copies track the sprite every frame (animation, flips, fading).
    /// </summary>
    public class SpriteOutline : MonoBehaviour
    {
        private static Material material;

        private SpriteRenderer source;
        private SpriteRenderer[] copies;
        private Color color = Color.white;
        private bool follow;

        /// <summary>Adds an outline around `source`. `thickness` is in the sprite's local units.</summary>
        public static SpriteOutline Add(SpriteRenderer source, Color color, bool follow, float thickness)
        {
            var existing = source.GetComponent<SpriteOutline>();
            if (existing != null) { existing.SetColor(color); return existing; }

            var o = source.gameObject.AddComponent<SpriteOutline>();
            o.source = source;
            o.follow = follow;
            o.color = color;
            if (material == null) material = Resources.Load<Material>("Silhouette"); // a material asset so the shader ships in builds

            Vector2[] dirs = { Vector2.up, Vector2.down, Vector2.left, Vector2.right, new Vector2(1, 1), new Vector2(-1, 1), new Vector2(1, -1), new Vector2(-1, -1) };
            o.copies = new SpriteRenderer[dirs.Length];
            for (int i = 0; i < dirs.Length; i++)
            {
                var go = new GameObject("Outline");
                go.transform.SetParent(source.transform, false);
                go.transform.localPosition = (Vector3)(dirs[i].normalized * thickness);
                var sr = go.AddComponent<SpriteRenderer>();
                sr.sharedMaterial = material;
                sr.sortingLayerID = source.sortingLayerID;
                sr.sortingOrder = source.sortingOrder - 1;
                o.copies[i] = sr;
            }
            o.Sync();
            return o;
        }

        public void SetColor(Color c) { color = c; Sync(); }

        private void OnEnable() => OutlineSettings.Changed += Sync;
        private void OnDisable() => OutlineSettings.Changed -= Sync;

        private void LateUpdate() { if (follow) Sync(); }

        private void Sync()
        {
            if (source == null || copies == null) return;
            bool visible = OutlineSettings.Enabled && source.enabled && source.gameObject.activeInHierarchy && source.sprite != null;
            var tint = new Color(color.r, color.g, color.b, color.a * source.color.a);
            foreach (var c in copies)
            {
                c.enabled = visible;
                if (!visible) continue;
                c.sprite = source.sprite;
                c.flipX = source.flipX;
                c.flipY = source.flipY;
                c.color = tint;
            }
        }
    }
}
