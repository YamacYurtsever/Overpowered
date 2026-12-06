using UnityEngine;

namespace Overpowered
{
    /// <summary>One sprite per card value, in the same order as <see cref="CardValues.All"/>.</summary>
    [CreateAssetMenu(menuName = "Overpowered/Card Set", fileName = "Card Set")]
    public class CardSet : ScriptableObject
    {
        [SerializeField] private Sprite[] sprites;

        public Sprite Get(int value)
        {
            int i = System.Array.IndexOf(CardValues.All, value);
            return i >= 0 && sprites != null && i < sprites.Length ? sprites[i] : null;
        }
    }
}
