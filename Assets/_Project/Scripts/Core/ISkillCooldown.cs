namespace Overpowered
{
    /// <summary>Anything with a cooldown the skill bar can show.</summary>
    public interface ISkillCooldown
    {
        float CooldownDuration { get; }
        float CooldownRemaining { get; }
    }

    /// <summary>A skill whose cooldown is ready again when a match starts. Called on every machine, so both the
    /// owner's timer (the skill bar, the input) and the server's check are cleared.</summary>
    public interface IResetCooldown
    {
        void ResetCooldown();
    }
}

namespace Overpowered
{
    /// <summary>A skill that can be unusable for a reason other than its cooldown (no cards on the ground, no bubbles...).
    /// The skill bar shows it dark while it is not available.</summary>
    public interface ISkillAvailable
    {
        bool Available { get; }
    }

    /// <summary>A skill whose icon changes while playing (McGregor's forms). Null means the agent's usual icon.</summary>
    public interface ISkillIcon
    {
        UnityEngine.Sprite Icon { get; }
    }

    /// <summary>A skill with charges (Marx's tiles). The skill bar shows how many are left and the time to the next
    /// one; the skill is only unusable while none are left.</summary>
    public interface ISkillCharges
    {
        int Charges { get; }
        int MaxCharges { get; }
    }
}
