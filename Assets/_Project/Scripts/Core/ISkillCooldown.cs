namespace Overpowered
{
    /// <summary>Anything with a cooldown the skill bar can show.</summary>
    public interface ISkillCooldown
    {
        float CooldownDuration { get; }
        float CooldownRemaining { get; }
    }
}
