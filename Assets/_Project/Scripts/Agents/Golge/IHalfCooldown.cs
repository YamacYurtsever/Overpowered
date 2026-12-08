namespace Overpowered
{
    /// <summary>
    /// A Gölge skill whose cooldown each half keeps on its own. Each machine that keeps a timer (the owner for input
    /// and the skill bar, the server for its check) swaps them when the player switches halves.
    /// </summary>
    public interface IHalfCooldown
    {
        /// <summary>When he splits, the new half starts with this skill ready (whatever this half's cooldown).</summary>
        void ReadyOtherHalf();
        /// <summary>Owner: trade this half's cooldown timer for the other half's (input and the skill bar).</summary>
        void SwapOwnerHalves();
        /// <summary>Server: the same for the server's check.</summary>
        void SwapServerHalves();
    }
}
