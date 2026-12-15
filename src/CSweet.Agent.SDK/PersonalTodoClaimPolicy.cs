using CSweet.WorkManagement.Contracts;

namespace CSweet.Agent.SDK;

/// <summary>Opt-in review performed before the SDK atomically claims a Ready personal item.</summary>
public interface IPersonalTodoClaimPolicy
{
    /// <summary>Lower values claim first. Equal priorities retain board rank and creation order.</summary>
    int GetPersonalTodoClaimPriority(PersonalTodoItem item) => 0;

    Task<PersonalTodoClaimDecision> EvaluatePersonalTodoClaimAsync(
        PersonalTodoItem item,
        AgentRuntimeContext context,
        CancellationToken cancellationToken);
}

public enum PersonalTodoClaimDecision
{
    Skip,
    Claim
}
