using UnityEngine;

namespace Overpowered
{
    /// <summary>Pulses a sprite yellow while its owner is stunned, and circles three stars above their head. Slowed ones tint blue.</summary>
    [RequireComponent(typeof(StatusEffects))]
    public class StunVisual : MonoBehaviour
    {
        [SerializeField] private SpriteRenderer target;
        [SerializeField] private Color stunColor = new Color(1f, 0.95f, 0.3f);

        [SerializeField] private Color slowColor = new Color(0.45f, 0.8f, 1f);

        private StatusEffects status;
        private Color baseColor = Color.white;
        private bool showing;
        private float hopStart = -10f, hopTime;
        private Vector3 hopBase;
        private bool hopping;
        private SpriteRenderer hopShadow;
        private SpriteRenderer[] stars;
        private static Sprite starSprite;

        private const int StarCount = 3;

        // A small yellow sparkle drawn in code (7 x 7, one pixel outline), shared by every stun
        private static Sprite StarSprite()
        {
            if (starSprite != null) return starSprite;
            string[] rows = { "...O...", "..OYO..", ".OYYYO.", "OYYWYYO", ".OYYYO.", "..OYO..", "...O..." };
            var tex = new Texture2D(7, 7, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
            for (int y = 0; y < 7; y++)
                for (int x = 0; x < 7; x++)
                {
                    char c = rows[6 - y][x];
                    tex.SetPixel(x, y, c == 'O' ? new Color(0.1f, 0.07f, 0.02f) : c == 'Y' ? new Color(1f, 0.85f, 0.2f) : c == 'W' ? Color.white : Color.clear);
                }
            tex.Apply();
            starSprite = Sprite.Create(tex, new Rect(0, 0, 7, 7), new Vector2(0.5f, 0.5f), 16f);
            return starSprite;
        }

        // Three stars circling above the head while stunned. They follow the sprite (so they rise with a launched body's hop).
        private void UpdateStars(bool on)
        {
            if (on && target.forceRenderingOff) on = false;
            if (!on)
            {
                if (stars != null) foreach (var st in stars) st.enabled = false;
                return;
            }
            if (stars == null)
            {
                stars = new SpriteRenderer[StarCount];
                for (int i = 0; i < StarCount; i++)
                {
                    var go = new GameObject("Stun Star", typeof(SpriteRenderer));
                    go.transform.SetParent(transform, false);
                    stars[i] = go.GetComponent<SpriteRenderer>();
                    stars[i].sprite = StarSprite();
                    stars[i].sortingLayerID = target.sortingLayerID;
                }
            }
            var b = target.bounds;
            var centre = new Vector3(b.center.x, b.max.y + 0.6f, 0f);
            for (int i = 0; i < StarCount; i++)
            {
                float a = Time.time * 6f + i * Mathf.PI * 2f / StarCount;
                float s = Mathf.Sin(a);
                stars[i].enabled = true;
                stars[i].transform.position = centre + new Vector3(Mathf.Cos(a) * 0.5f, s * 0.14f, 0f);
                stars[i].transform.localScale = Vector3.one * (0.8f + 0.1f * s);          // the near ones are bigger
                stars[i].sortingOrder = target.sortingOrder + (s < 0f ? 6 : -1);             // the far ones pass behind the head
            }
        }

        private void Awake()
        {
            status = GetComponent<StatusEffects>();
            if (target != null) baseColor = target.color;
            status.Launched += OnLaunched;
        }

        private void OnDestroy() { if (status != null) status.Launched -= OnLaunched; }

        private void OnLaunched(float seconds)
        {
            if (target == null) return;
            if (!hopping) hopBase = target.transform.localPosition;
            hopStart = Time.time;
            hopTime = seconds;
            hopping = true;
        }

        // Up in the air and back down: a hop of the sprite (the body itself stays where it is)
        private void LateUpdate()
        {
            if (!hopping || target == null) return;
            float t = (Time.time - hopStart) / Mathf.Max(0.01f, hopTime);
            if (t >= 1f)
            {
                target.transform.localPosition = hopBase;
                target.transform.localRotation = Quaternion.identity;
                hopping = false;
                if (hopShadow != null) hopShadow.enabled = false;
                return;
            }
            float h = Mathf.Sin(t * Mathf.PI);
            target.transform.localPosition = hopBase + Vector3.up * (h * 1.7f);
            // tumbling in the air: a wobble that settles as they come down
            target.transform.localRotation = Quaternion.Euler(0f, 0f, Mathf.Sin(t * Mathf.PI * 3f) * 25f * (1f - t));

            // their shadow stays on the ground, smaller and lighter the higher they are
            if (hopShadow == null)
            {
                var go = new GameObject("Hop Shadow", typeof(SpriteRenderer));
                go.transform.SetParent(target.transform.parent, false);
                hopShadow = go.GetComponent<SpriteRenderer>();
                hopShadow.sortingLayerID = target.sortingLayerID;
                hopShadow.sortingOrder = target.sortingOrder - 2;
            }
            hopShadow.enabled = true;
            hopShadow.sprite = target.sprite;
            hopShadow.color = new Color(0f, 0f, 0f, 0.35f * (1f - 0.5f * h));
            hopShadow.transform.localPosition = hopBase + Vector3.down * 0.35f;
            hopShadow.transform.localScale = new Vector3(1f - 0.3f * h, 0.3f * (1f - 0.3f * h), 1f);
        }

        private void Update()
        {
            if (target == null) return;
            if (status.IsStunned)
            {
                showing = true;
                float pulse = 0.5f + 0.5f * Mathf.Sin(Time.time * 22f);
                target.color = Color.Lerp(baseColor, stunColor, 0.35f + 0.5f * pulse);
                UpdateStars(true);
            }
            else if (status.IsSlowed)
            {
                UpdateStars(false);
                showing = true;
                target.color = Color.Lerp(baseColor, slowColor, 0.55f);
            }
            else if (showing)
            {
                UpdateStars(false);
                showing = false;
                target.color = baseColor;
            }
        }
    }
}
