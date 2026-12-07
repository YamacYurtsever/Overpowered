namespace Overpowered
{
    /// <summary>The dollar values a card can have.</summary>
    public static class CardValues
    {
        public static readonly int[] All = { 5, 10, 15, 20, 25 };

        /// <summary>A card's damage: the same flat part for every card plus a small part for its value,
        /// so a $25 card hits harder than a $5 one without dwarfing it.</summary>
        public static float Damage(int value, float baseDamage, float perDollar) => baseDamage + value * perDollar;
    }
}
