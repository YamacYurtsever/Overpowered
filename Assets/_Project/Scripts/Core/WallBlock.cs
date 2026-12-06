using System.Collections.Generic;
using UnityEngine;

namespace Overpowered
{
    /// <summary>One 1 by 1 block of an inner wall, on the tile grid. BreakableWalls cracks and breaks it.</summary>
    public class WallBlock : MonoBehaviour
    {
        public static readonly Dictionary<Vector2Int, WallBlock> All = new Dictionary<Vector2Int, WallBlock>();

        private Collider2D solid;
        private SpriteRenderer crack;
        private readonly List<SpriteRenderer> renderers = new List<SpriteRenderer>();

        public Vector2Int Cell { get; private set; }
        public bool Broken { get; private set; }

        private void Awake()
        {
            Cell = new Vector2Int(Mathf.FloorToInt(transform.position.x), Mathf.FloorToInt(transform.position.y));
            solid = GetComponent<Collider2D>();
            GetComponentsInChildren(true, renderers);
        }

        private void OnEnable() => All[Cell] = this;
        private void OnDisable() { if (All.TryGetValue(Cell, out var b) && b == this) All.Remove(Cell); }

        public void Crack(Sprite stage, bool fx)
        {
            if (Broken) return;
            if (crack == null)
            {
                var go = new GameObject("Cracks", typeof(SpriteRenderer));
                go.transform.SetParent(transform, false);
                crack = go.GetComponent<SpriteRenderer>();
                crack.sortingOrder = -4; // over the bricks
            }
            crack.sprite = stage;
            crack.enabled = stage != null;
            if (fx) AudioManager.Play("club_hit", transform.position, 0.7f, 0.6f, 0.1f);
        }

        public void Break(bool fx, Sprite ring)
        {
            if (Broken) return;
            Broken = true;
            solid.enabled = false;
            foreach (var r in renderers) r.enabled = false;
            if (crack != null) crack.enabled = false;
            if (!fx) return;
            AudioManager.Play("mountain", transform.position, 0.6f, 1.6f, 0.1f);
            if (ring != null)
            {
                var go = new GameObject("Rubble", typeof(SpriteRenderer));
                go.transform.SetParent(SceneContainers.Fx, false);
                go.transform.position = transform.position;
                var sr = go.GetComponent<SpriteRenderer>();
                sr.sprite = ring;
                sr.color = new Color(0.75f, 0.7f, 0.65f, 0.9f);
                sr.sortingOrder = 9;
                go.AddComponent<FadeAway>().Begin(0.6f, 1.6f, 0.3f);
            }
            var local = NetPlayer.Local;
            if (local != null && CameraRig.Instance != null && Vector2.Distance(local.transform.position, transform.position) < 3f) CameraRig.Instance.Shake(0.15f);
        }

        public void Restore()
        {
            Broken = false;
            solid.enabled = true;
            foreach (var r in renderers) r.enabled = true;
            if (crack != null) crack.enabled = false;
        }
    }
}
