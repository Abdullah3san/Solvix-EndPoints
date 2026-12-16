namespace Solvix.Modules.Tenancy.Domain;

/// <summary>
/// The manual plan catalogue. Plans are sold and tracked by the platform owner by hand
/// (no payment provider): a plan is a named set of default limits that the owner may
/// override per company.
/// </summary>
public static class SubscriptionPlans
{
    public const string Trial = "trial";
    public const string Starter = "starter";
    public const string Business = "business";
    public const string Enterprise = "enterprise";
    public const string Custom = "custom";

    public const int DefaultTrialDays = 14;
    public const int DefaultGraceDays = 3;
    public const int MaxGraceDays = 60;

    public static IReadOnlyList<PlanDefinition> All { get; } =
    [
        new(Trial, "Trial", 10, 5),
        new(Starter, "Starter", 25, 5),
        new(Business, "Business", 100, 25),
        new(Enterprise, "Enterprise", null, null),
        new(Custom, "Custom", null, null),
    ];

    public static PlanDefinition? Find(string? code) =>
        All.FirstOrDefault(p => string.Equals(p.Code, code?.Trim(), StringComparison.OrdinalIgnoreCase));

    public static PlanDefinition Require(string? code) =>
        Find(code) ?? throw new Solvix.SharedKernel.Exceptions.ValidationException("planCode", $"Unknown plan '{code}'.");
}

/// <param name="MaxDevices">Default device limit; null means unlimited.</param>
/// <param name="MaxUsers">Default user limit; null means unlimited.</param>
public sealed record PlanDefinition(string Code, string Name, int? MaxDevices, int? MaxUsers);
