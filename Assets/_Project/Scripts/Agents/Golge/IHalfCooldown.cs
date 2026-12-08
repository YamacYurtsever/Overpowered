namespace Overpowered
{
    /// <summary>
    /// A Gölge skill whose cooldown each half keeps on its own. Each machine that keeps a timer (the owner for input
    /// and the skill bar, the server for its check) swaps them when the player switches halves.
    /// </summary>
    public interface IHalfCooldown
    {
        /// <summary>The other half starts with the same cooldown as this one (when he splits).</summary>
        void CopyToOtherHalf();
        /// <summary>Owner: trade this half's cooldown timer for the other half's (input and the skill bar).</summary>
        void SwapOwnerHalves();
        /// <summary>Server: the same for the server's check.</summary>
        void SwapServerHalves();
    }
}
