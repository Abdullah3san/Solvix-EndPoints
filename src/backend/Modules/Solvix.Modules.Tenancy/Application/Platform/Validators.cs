namespace Solvix.Modules.Tenancy.Application.Platform;

using FluentValidation;
using Solvix.Modules.Tenancy.Domain;
using Solvix.SharedKernel.Tenancy;

public sealed class CreateCompanyRequestValidator : AbstractValidator<CreateCompanyRequest>
{
    public CreateCompanyRequestValidator()
    {
        RuleFor(x => x.CompanyName).NotEmpty().MaximumLength(Tenant.NameMaxLength);
        RuleFor(x => x.Slug)
            .Must(s => string.IsNullOrWhiteSpace(s) || Slug.IsValid(s.Trim().ToLowerInvariant()))
            .WithMessage($"Slug must be {Slug.MinLength}-{Slug.MaxLength} lowercase letters, digits or hyphens and must not be reserved.");
        RuleFor(x => x.OwnerEmail).NotEmpty().EmailAddress().MaximumLength(320);
        RuleFor(x => x.OwnerDisplayName).NotEmpty().MaximumLength(200);
        RuleFor(x => x.PlanCode).NotEmpty().Must(c => SubscriptionPlans.Find(c) is not null).WithMessage("Unknown plan.");
        RuleFor(x => x.MaxDevices).GreaterThan(0).When(x => x.MaxDevices.HasValue);
        RuleFor(x => x.MaxUsers).GreaterThan(0).When(x => x.MaxUsers.HasValue);
        RuleFor(x => x.Notes).MaximumLength(TenantSubscription.NotesMaxLength);
    }
}

public sealed class UpdateSubscriptionRequestValidator : AbstractValidator<UpdateSubscriptionRequest>
{
    public UpdateSubscriptionRequestValidator()
    {
        RuleFor(x => x.PlanCode).NotEmpty().Must(c => SubscriptionPlans.Find(c) is not null).WithMessage("Unknown plan.");
        RuleFor(x => x.Status).IsInEnum();
        RuleFor(x => x.GraceDays).InclusiveBetween(0, SubscriptionPlans.MaxGraceDays);
        RuleFor(x => x.MaxDevices).GreaterThan(0).When(x => x.MaxDevices.HasValue);
        RuleFor(x => x.MaxUsers).GreaterThan(0).When(x => x.MaxUsers.HasValue);
        RuleFor(x => x.Notes).MaximumLength(TenantSubscription.NotesMaxLength);
    }
}
