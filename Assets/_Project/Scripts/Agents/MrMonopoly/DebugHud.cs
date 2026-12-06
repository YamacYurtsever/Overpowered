using UnityEngine;

namespace Overpowered
{
    /// <summary>Temporary on-screen counters (bag, ground cards, speed), drawn with the pixel font. Replaced by the real HUD in M4.</summary>
    [RequireComponent(typeof(Bag))]
    public class DebugHud : MonoBehaviour
    {
        [SerializeField] private Texture2D pixelFont;

        private Bag bag;
        private PlayerController movement;
        private PixelText label;

        private void Awake()
        {
            bag = GetComponent<Bag>();
            movement = GetComponent<PlayerController>();
        }

        private void Start()
        {
            var canvas = FindAnyObjectByType<Canvas>();
            if (canvas == null) return;

            var rt = new GameObject("Debug Text", typeof(RectTransform)).GetComponent<RectTransform>();
            rt.SetParent(canvas.transform, false);
            rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 1f);
            rt.anchoredPosition = new Vector2(28f, -24f);
            rt.sizeDelta = new Vector2(1400f, 320f);
            label = rt.gameObject.AddComponent<PixelText>();
            label.Configure(pixelFont, 5f, PixelText.Anchor.TopLeft, Color.white, true);
            label.raycastTarget = false;
        }

        private void Update()
        {
            if (label == null) return;

            string bagLines = !bag.HasBag
                ? "NO BAG\nWALK OVER IT TO GET IT BACK"
                : $"BAG: {bag.Count} CARDS (${bag.Money})\n" + (bag.Count > 0 ? $"NEXT CARD: ${bag.NextValue}" : "NEXT CARD: (BAG EMPTY)");

            label.Text = bagLines + $"\nGROUND CARDS: {GroundCard.All.Count}\nSPEED: {movement.SpeedMultiplier * 100f:0}%";
        }
    }
}
