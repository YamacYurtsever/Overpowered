using UnityEngine;

namespace Overpowered
{
    /// <summary>The walkable area inside the border walls.</summary>
    public class Arena : MonoBehaviour
    {
        public static Arena Instance { get; private set; }

        [SerializeField] private Rect playArea = new Rect(-15f, -10f, 30f, 20f);

        public Rect PlayArea => playArea;

        private void Awake() => Instance = this;

        /// <summary>Pulls a point inside the play area, keeping `margin` away from the edge.</summary>
        public Vector2 Clamp(Vector2 p, float margin)
        {
            return new Vector2(
                Mathf.Clamp(p.x, playArea.xMin + margin, playArea.xMax - margin),
                Mathf.Clamp(p.y, playArea.yMin + margin, playArea.yMax - margin));
        }
    }
}
