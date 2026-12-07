using UnityEngine;

namespace Overpowered
{
    /// <summary>
    /// The walkable area inside the border walls. A round arena has a radius; its rectangle is the box around it
    /// (the tile grid and other rectangle checks use that). A radius of 0 makes it a plain rectangle.
    /// </summary>
    public class Arena : MonoBehaviour
    {
        public static Arena Instance { get; private set; }

        [SerializeField] private Rect playArea = new Rect(-19f, -19f, 38f, 38f);
        [Tooltip("Round arena: the walkable radius around the middle of the play area. 0 = rectangle.")]
        [SerializeField] private float radius = 19f;

        public Rect PlayArea => playArea;
        public bool IsRound => radius > 0f;
        public float Radius => radius;

        private void Awake() => Instance = this;

        /// <summary>Pulls a point inside the play area, keeping `margin` away from the edge.</summary>
        public Vector2 Clamp(Vector2 p, float margin)
        {
            p = new Vector2(
                Mathf.Clamp(p.x, playArea.xMin + margin, playArea.xMax - margin),
                Mathf.Clamp(p.y, playArea.yMin + margin, playArea.yMax - margin));
            if (!IsRound) return p;
            Vector2 c = playArea.center;
            Vector2 off = p - c;
            float max = Mathf.Max(0.01f, radius - margin);
            return off.sqrMagnitude > max * max ? c + off.normalized * max : p;
        }

        /// <summary>True if the whole 1 by 1 grid cell lies inside the walkable area.</summary>
        public bool ContainsCell(Vector2Int c)
        {
            if (c.x < playArea.xMin || c.x + 1 > playArea.xMax || c.y < playArea.yMin || c.y + 1 > playArea.yMax) return false;
            if (!IsRound) return true;
            Vector2 center = playArea.center;
            float r2 = radius * radius;
            for (int dx = 0; dx <= 1; dx++)
                for (int dy = 0; dy <= 1; dy++)
                    if ((new Vector2(c.x + dx, c.y + dy) - center).sqrMagnitude > r2) return false;
            return true;
        }
    }
}
