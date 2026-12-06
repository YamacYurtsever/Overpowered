using UnityEngine;

namespace Overpowered
{
    /// <summary>When the bag holds at least `threshold` dollars it glows gold, and shakes the screen once as it crosses.</summary>
    [RequireComponent(typeof(Bag), typeof(PlayerAim))]
    public class BagThreshold : MonoBehaviour
    {
        [SerializeField] private int threshold = 500;
        [SerializeField] private Color glow = new Color(1f, 0.85f, 0.25f);

        private Bag bag;
        private PlayerAim aim;
        private bool wasOver;

        private void Awake()
        {
            bag = GetComponent<Bag>();
            aim = GetComponent<PlayerAim>();
        }

        private void Update()
        {
            var sr = aim.WeaponRenderer;
            if (sr == null) return;

            bool over = bag.HasBag && bag.Money >= threshold;
            if (over && !wasOver)
            {
                AudioManager.Play("threshold", transform.position, 0.8f);
                if (CameraRig.Instance != null && GetComponent<NetPlayer>() != null && GetComponent<NetPlayer>().IsOwner) CameraRig.Instance.Shake(0.2f);
            }
            wasOver = over;

            sr.color = over ? Color.Lerp(Color.white, glow, 0.35f + 0.3f * Mathf.Sin(Time.time * 8f)) : Color.white;
        }
    }
}
