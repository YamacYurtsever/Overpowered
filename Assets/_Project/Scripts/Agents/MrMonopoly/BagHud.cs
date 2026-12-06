using UnityEngine;

namespace Overpowered
{
    /// <summary>Mr. Monopoly's HUD panel: what is in the bag and how slow it makes him.</summary>
    public class BagHud : MonoBehaviour, IHudInfo
    {
        private Bag bag;
        private PlayerController move;

        private void Awake()
        {
            bag = GetComponent<Bag>();
            move = GetComponent<PlayerController>();
        }

        public string HudText => bag.HasBag
            ? $"BAG ${bag.Money}\n{bag.Count} CARDS  NEXT ${bag.NextValue}\nSPEED {move.SpeedMultiplier * 100f:0}%"
            : "NO BAG\nWALK OVER IT TO GET IT BACK";
    }
}
