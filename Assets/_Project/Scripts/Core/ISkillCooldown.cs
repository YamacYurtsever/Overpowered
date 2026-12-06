namespace Overpowered
{
    /// <summary>Anything with a cooldown the skill bar can show.</summary>
    public interface ISkillCooldown
    {
        float CooldownDuration { get; }
        float CooldownRemaining { get; }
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

    /// <summary>A skill with charges (Marx's tiles). The skill bar shows how many are left and the time to the next
    /// one; the skill is only unusable while none are left.</summary>
    public interface ISkillCharges
    {
        int Charges { get; }
        int MaxCharges { get; }
    }
}
