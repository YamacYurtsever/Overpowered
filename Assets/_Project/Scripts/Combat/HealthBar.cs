using UnityEngine;

namespace Overpowered
{
    /// <summary>World-space health bar built from a 1x1 sprite. Does not flip with the body.</summary>
    [RequireComponent(typeof(Health))]
    public class HealthBar : MonoBehaviour
    {
        [SerializeField] private Sprite pixel;
        [SerializeField] private Vector2 size = new Vector2(1.1f, 0.14f);
        [SerializeField] private float height = 0.7f;
        [SerializeField] private Color full = new Color(0.35f, 0.9f, 0.4f);
        [SerializeField] private Color empty = new Color(0.95f, 0.25f, 0.2f);

        private Health health;
        private Transform root;
        private Transform fill;
        private SpriteRenderer fillRenderer;

        private void Awake()
        {
            health = GetComponent<Health>();

            root = new GameObject("Health Bar").transform;
            root.SetParent(transform, false);
            root.localPosition = new Vector3(0f, height, 0f);

            var border = Make("Border", new Color(0f, 0f, 0f, 0.85f), 20);
            border.localScale = new Vector3(size.x + 0.08f, size.y + 0.08f, 1f);
            var back = Make("Back", new Color(0.2f, 0.2f, 0.2f, 1f), 21);
            back.localScale = new Vector3(size.x, size.y, 1f);
            fill = Make("Fill", full, 22);
            fillRenderer = fill.GetComponent<SpriteRenderer>();
        }

        private Transform Make(string name, Color color, int order)
        {
            var go = new GameObject(name);
            go.transform.SetParent(root, false);
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = pixel;
            sr.color = color;
            sr.sortingOrder = order;
            return go.transform;
        }

        private void Start() => Refresh();

        private void OnEnable()
        {
            health.Damaged += OnChanged;
            health.Changed += Refresh;
            health.Revived += Refresh;
            health.Died += Hide;
            Refresh();
        }

        private void OnDisable()
        {
            health.Damaged -= OnChanged;
            health.Changed -= Refresh;
            health.Revived -= Refresh;
            health.Died -= Hide;
        }

        private void OnChanged(float damage, Vector2 dir) => Refresh();
        private void Hide() { if (root != null) root.gameObject.SetActive(false); }

        private void Refresh()
        {
            if (root == null) return;
            root.gameObject.SetActive(!health.IsDead);
            float t = health.Max > 0f ? health.Current / health.Max : 0f;
            float w = size.x * t;
            fill.localScale = new Vector3(Mathf.Max(w, 0f), size.y, 1f);
            fill.localPosition = new Vector3(-size.x * 0.5f + w * 0.5f, 0f, 0f);
            fillRenderer.color = Color.Lerp(empty, full, t);
        }
    }
}
