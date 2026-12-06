using UnityEngine;

namespace Overpowered
{
    /// <summary>Temporary on-screen counters: bag contents and cards on the ground. Replaced by the real HUD in M4.</summary>
    [RequireComponent(typeof(Bag))]
    public class DebugHud : MonoBehaviour
    {
        private Bag bag;
        private GUIStyle style;

        private void Awake() => bag = GetComponent<Bag>();

        private void OnGUI()
        {
            style ??= new GUIStyle(GUI.skin.label) { fontSize = 20, fontStyle = FontStyle.Bold };
            GUI.Label(new Rect(14, 10, 600, 30), $"Bag: {bag.Count} cards  (${bag.Money})", style);
            GUI.Label(new Rect(14, 38, 600, 30), bag.Count > 0 ? $"Next card: ${bag.NextValue}" : "Next card: (bag empty)", style);
            GUI.Label(new Rect(14, 66, 600, 30), $"Ground cards: {GroundCard.All.Count}", style);
        }
    }
}
