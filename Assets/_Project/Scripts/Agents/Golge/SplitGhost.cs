using UnityEngine;

namespace Overpowered
{
    /// <summary>
    /// The splitting animation on Gölge: two purple copies of him pull apart to each side, wobbling harder and harder,
    /// until the other half comes out. Follows his sprite and facing; destroys itself at the end.
    /// </summary>
    public class SplitGhost : MonoBehaviour
    {
        private SpriteRenderer source;
        private SpriteRenderer[] ghosts;
        private float seconds, t;

        public static void Play(SpriteRenderer body, float seconds)
        {
            if (body == null) return;
            var go = new GameObject("Split Ghost", typeof(SplitGhost));
            go.transform.SetParent(body.transform, false);
            go.GetComponent<SplitGhost>().Begin(body, seconds);
        }

        private void Begin(SpriteRenderer body, float seconds)
        {
            source = body;
            this.seconds = Mathf.Max(0.05f, seconds);
            ghosts = new SpriteRenderer[2];
            for (int i = 0; i < 2; i++)
            {
                var g = new GameObject("Ghost", typeof(SpriteRenderer)).GetComponent<SpriteRenderer>();
                g.transform.SetParent(transform, false);
                g.sortingLayerID = body.sortingLayerID;
                g.sortingOrder = body.sortingOrder - 1; // behind him: a purple shape pulling out of each side
                var silhouette = Resources.Load<Material>("Silhouette");
                if (silhouette != null) g.sharedMaterial = silhouette;
                ghosts[i] = g;
            }
        }

        private void LateUpdate()
        {
            t += Time.deltaTime;
            if (source == null || t >= seconds) { Destroy(gameObject); return; }
            float k = t / seconds;
            float apart = Mathf.Lerp(0.04f, 0.32f, k * k);                    // they pull apart faster near the end
            float wobble = Mathf.Sin(t * Mathf.Lerp(30f, 70f, k)) * 0.05f * (0.4f + k);
            for (int i = 0; i < 2; i++)
            {
                var g = ghosts[i];
                g.sprite = source.sprite;
                g.flipX = source.flipX;
                float side = i == 0 ? -1f : 1f;
                g.transform.localPosition = new Vector3(side * (apart + wobble), 0f, 0f);
                g.color = new Color(0.68f, 0.4f, 1f, 0.55f + 0.4f * k);
            }
        }
    }
}
