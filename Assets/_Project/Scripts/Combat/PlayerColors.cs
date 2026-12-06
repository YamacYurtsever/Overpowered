using UnityEngine;

namespace Overpowered
{
    /// <summary>One color per player, used for outlines and names. Picked to stand out on the slate floor and from each other.</summary>
    public static class PlayerColors
    {
        public static readonly Color[] Palette =
        {
            new Color32(235, 64, 52, 255),   // red
            new Color32(66, 135, 245, 255),  // blue
            new Color32(255, 150, 40, 255),  // orange
            new Color32(170, 90, 230, 255),  // purple
            new Color32(50, 220, 220, 255),  // cyan
            new Color32(255, 110, 190, 255), // pink
            new Color32(150, 230, 50, 255),  // lime
            new Color32(240, 240, 240, 255), // white
        };

        public static readonly Color Neutral = new Color(0.6f, 0.6f, 0.6f);

        public static Color Get(int index) => index >= 0 ? Palette[index % Palette.Length] : Neutral;

        public static string Hex(Color c) => ColorUtility.ToHtmlStringRGB(c);
    }
}
