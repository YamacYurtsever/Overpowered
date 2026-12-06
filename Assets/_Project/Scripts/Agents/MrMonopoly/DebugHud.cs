using UnityEngine;

namespace Overpowered
{
    /// <summary>Temporary on-screen counters: bag contents and cards on the ground. Replaced by the real HUD in M4.</summary>
    [RequireComponent(typeof(Bag))]
    public class DebugHud : MonoBehaviour
    {
        private Bag bag;
        private PlayerController movement;
        private GUIStyle style;

        private void Awake()
        {
            bag = GetComponent<Bag>();
            movement = GetComponent<PlayerController>();
        }

        private void OnGUI()
        {
            style ??= new GUIStyle(GUI.skin.label) { fontSize = 20, fontStyle = FontStyle.Bold };
            if (!bag.HasBag)
            {
                GUI.Label(new Rect(14, 10, 600, 30), "NO BAG", style);
                GUI.Label(new Rect(14, 38, 600, 30), "Walk over it to get it back", style);
            }
            else
            {
                GUI.Label(new Rect(14, 10, 600, 30), $"Bag: {bag.Count} cards  (${bag.Money})", style);
                GUI.Label(new Rect(14, 38, 600, 30), bag.Count > 0 ? $"Next card: ${bag.NextValue}" : "Next card: (bag empty)", style);
            }
            GUI.Label(new Rect(14, 94, 600, 30), $"Speed: {movement.SpeedMultiplier * 100f:0}%", style);
            GUI.Label(new Rect(14, 66, 600, 30), $"Ground cards: {GroundCard.All.Count}", style);
        }
    }
}
