namespace Solvix.IntegrationTests.Tests;

using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Solvix.IntegrationTests.Fixtures;
using Solvix.Modules.Identity.Application.Auth;
using Solvix.Modules.Identity.Application.Members;
using Solvix.Modules.Tenancy.Application.Platform;
using Solvix.Modules.Tenancy.Domain;
using Solvix.SharedKernel.Identity;
using Solvix.SharedKernel.Results;
using Solvix.SharedKernel.Tenancy;

/// <summary>
/// The owner dashboard API: invite-only onboarding, temporary passwords, subscription terms and
/// their enforcement, suspension and the audit trail.
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class PlatformOwnerTests(ApiFixture fixture)
{
    [Fact]
    public async Task Public_self_registration_no_longer_exists()
    {
        using var client = fixture.CreateClient();
        var response = await client.PostAsJsonAsync(
            "/api/v1/tenant/register",
            new { companyName = "Sneaky", ownerEmail = "x@example.test", ownerDisplayName = "X", ownerPassword = "Passw0rd!Secure" },
            ApiFixture.Json);
        Assert.True(response.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.MethodNotAllowed, response.StatusCode.ToString());
    }

    [Fact]
    public async Task Platform_api_is_closed_to_everyone_but_the_platform_owner()
    {
        var tenant = await fixture.RegisterTenantAsync();

        using var anonymous = fixture.CreateClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync("/api/v1/platform/tenants")).StatusCode);

        // A company owner's token is not enough...
        using var ownerClient = fixture.CreateClient(tenant.Token);
        Assert.Equal(HttpStatusCode.Forbidden, (await ownerClient.GetAsync("/api/v1/platform/tenants")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await ownerClient.GetAsync("/api/v1/platform/summary")).StatusCode);

        // ...and cannot sign in through the platform door either (same error as a wrong password).
        var login = await anonymous.PostAsJsonAsync(
            "/api/v1/platform/auth/login", new LoginRequest(tenant.OwnerEmail, tenant.OwnerPassword, null), ApiFixture.Json);
        await HttpAssert.ProblemAsync(login, HttpStatusCode.Unauthorized, "unauthorized");

        // The platform token carries no tenant, so every tenant endpoint refuses it.
        using var platform = await fixture.CreatePlatformClientAsync();
        Assert.Equal(HttpStatusCode.Forbidden, (await platform.GetAsync("/api/v1/branches")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await platform.GetAsync("/api/v1/tenant")).StatusCode);
    }

    [Fact]
    public async Task Platform_login_rejects_wrong_password_and_unknown_user()
    {
        using var client = fixture.CreateClient();
        await HttpAssert.ProblemAsync(
            await client.PostAsJsonAsync("/api/v1/platform/auth/login", new LoginRequest(SolvixApiFactory.PlatformOwnerEmail, "Wrong-password-1", null), ApiFixture.Json),
            HttpStatusCode.Unauthorized);
        await HttpAssert.ProblemAsync(
            await client.PostAsJsonAsync("/api/v1/platform/auth/login", new LoginRequest("nobody@example.test", "Wrong-password-1", null), ApiFixture.Json),
            HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Creating_a_company_validates_input_and_rejects_duplicates()
    {
        var existing = await fixture.RegisterTenantAsync();
        using var platform = await fixture.CreatePlatformClientAsync();

        var invalid = await platform.PostAsJsonAsync("/api/v1/platform/tenants",
            new { companyName = "", slug = "bad slug", ownerEmail = "not-an-email", ownerDisplayName = "", planCode = "nope" }, ApiFixture.Json);
        var problem = await HttpAssert.ProblemAsync(invalid, HttpStatusCode.BadRequest, "validation_failed");
        foreach (var field in new[] { "companyName", "slug", "ownerEmail", "ownerDisplayName", "planCode" })
        {
            Assert.True(problem.GetProperty("errors").TryGetProperty(field, out _), $"missing error for {field}: {problem}");
        }

        var dupSlug = await platform.PostAsJsonAsync("/api/v1/platform/tenants",
            new CreateCompanyRequest("Y", existing.Slug, $"{Guid.NewGuid():N}@example.test", "Y", "starter", null, null, null, null), ApiFixture.Json);
        await HttpAssert.ProblemAsync(dupSlug, HttpStatusCode.Conflict, "conflict");

        var dupEmail = await platform.PostAsJsonAsync("/api/v1/platform/tenants",
            new CreateCompanyRequest("Z", null, existing.OwnerEmail, "Z", "starter", null, null, null, null), ApiFixture.Json);
        await HttpAssert.ProblemAsync(dupEmail, HttpStatusCode.Conflict, "conflict");

        var availability = await HttpAssert.OkAsync<SlugAvailabilityResponse>(await platform.GetAsync($"/api/v1/platform/tenants/slug-availability?slug={existing.Slug}"));
        Assert.False(availability.IsAvailable);
    }

    [Fact]
    public async Task New_company_owner_must_replace_the_temporary_password_before_doing_anything()
    {
        using var platform = await fixture.CreatePlatformClientAsync();
        var slug = $"onb-{Guid.NewGuid():N}"[..16];
        var email = $"owner-{slug}@example.test";
        var created = await HttpAssert.OkAsync<CreateCompanyResponse>(
            await platform.PostAsJsonAsync("/api/v1/platform/tenants",
                new CreateCompanyRequest("Onboarding Co", slug, email, "Olivia Owner", SubscriptionPlans.Trial, null, null, null, "from a sales call"), ApiFixture.Json),
            HttpStatusCode.Created);

        Assert.Equal(email, created.OwnerEmail);
        Assert.True(created.TemporaryPassword.Length >= PasswordPolicy.MinLength);
        Assert.Contains(created.TemporaryPassword, c => char.IsLetter(c));
        Assert.Contains(created.TemporaryPassword, c => char.IsDigit(c));

        // Trial defaults: 14 days, the trial plan's limits, owner is a member.
        var subscription = created.Company.Subscription!;
        Assert.Equal(SubscriptionPlans.Trial, subscription.PlanCode);
        Assert.Equal(SubscriptionState.Trial, subscription.State);
        Assert.Equal(10, subscription.MaxDevices);
        Assert.Equal(5, subscription.MaxUsers);
        Assert.InRange(subscription.DaysRemaining!.Value, 12, 14);
        var member = Assert.Single(created.Company.Members);
        Assert.Equal(TenantRole.Owner, member.Role);
        Assert.True(member.MustChangePassword);

        var auth = await fixture.LoginAsync(email, created.TemporaryPassword);
        Assert.True(auth.MustChangePassword);
        using var owner = fixture.CreateClient(auth.AccessToken);

        // Everything but "who am I" and "change my password" is refused while the password is temporary.
        await HttpAssert.ProblemAsync(await owner.GetAsync("/api/v1/branches"), HttpStatusCode.Forbidden, "password_change_required");
        var me = await HttpAssert.OkAsync<CurrentUserDto>(await owner.GetAsync("/api/v1/auth/me"));
        Assert.True(me.MustChangePassword);

        // Wrong current password and reusing the temporary one are rejected.
        await HttpAssert.ProblemAsync(
            await owner.PostAsJsonAsync("/api/v1/auth/change-password", new ChangePasswordRequest("Wrong-password-1", "Brand-new-Passw0rd"), ApiFixture.Json),
            HttpStatusCode.BadRequest, "validation_failed");
        await HttpAssert.ProblemAsync(
            await owner.PostAsJsonAsync("/api/v1/auth/change-password", new ChangePasswordRequest(created.TemporaryPassword, created.TemporaryPassword), ApiFixture.Json),
            HttpStatusCode.BadRequest, "validation_failed");
        await HttpAssert.ProblemAsync(
            await owner.PostAsJsonAsync("/api/v1/auth/change-password", new ChangePasswordRequest(created.TemporaryPassword, "short"), ApiFixture.Json),
            HttpStatusCode.BadRequest, "validation_failed");

        var changed = await HttpAssert.OkAsync<AuthResponse>(
            await owner.PostAsJsonAsync("/api/v1/auth/change-password", new ChangePasswordRequest(created.TemporaryPassword, "Brand-new-Passw0rd"), ApiFixture.Json));
        Assert.False(changed.MustChangePassword);

        // The fresh token works everywhere; the old temporary password no longer signs in.
        using var after = fixture.CreateClient(changed.AccessToken);
        Assert.Equal(HttpStatusCode.OK, (await after.GetAsync("/api/v1/branches")).StatusCode);
        using var anonymous = fixture.CreateClient();
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await anonymous.PostAsJsonAsync("/api/v1/auth/login", new LoginRequest(email, created.TemporaryPassword, null), ApiFixture.Json)).StatusCode);
        Assert.False((await fixture.LoginAsync(email, "Brand-new-Passw0rd")).MustChangePassword);
    }

    [Fact]
    public async Task Resetting_a_password_issues_a_one_time_value_and_forces_a_change()
    {
        var tenant = await fixture.RegisterTenantAsync();
        var other = await fixture.RegisterTenantAsync();
        using var platform = await fixture.CreatePlatformClientAsync();
        var detail = await HttpAssert.OkAsync<PlatformTenantDetail>(await platform.GetAsync($"/api/v1/platform/tenants/{tenant.TenantId}"));
        var ownerId = Assert.Single(detail.Members).UserId;

        var reset = await HttpAssert.OkAsync<ResetPasswordResponse>(
            await platform.PostAsync($"/api/v1/platform/tenants/{tenant.TenantId}/members/{ownerId}/reset-password", null));
        Assert.Equal(tenant.OwnerEmail, reset.Email);
        Assert.NotEqual(tenant.OwnerPassword, reset.TemporaryPassword);

        // The old password is dead, the temporary one works but demands a change.
        using var anonymous = fixture.CreateClient();
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await anonymous.PostAsJsonAsync("/api/v1/auth/login", new LoginRequest(tenant.OwnerEmail, tenant.OwnerPassword, null), ApiFixture.Json)).StatusCode);
        var auth = await fixture.LoginAsync(tenant.OwnerEmail, reset.TemporaryPassword);
        Assert.True(auth.MustChangePassword);

        // Two resets never produce the same value.
        var second = await HttpAssert.OkAsync<ResetPasswordResponse>(
            await platform.PostAsync($"/api/v1/platform/tenants/{tenant.TenantId}/members/{ownerId}/reset-password", null));
        Assert.NotEqual(reset.TemporaryPassword, second.TemporaryPassword);

        // A user of another company cannot be reset through this company, and the platform owner is untouchable.
        var otherOwner = Assert.Single((await HttpAssert.OkAsync<PlatformTenantDetail>(await platform.GetAsync($"/api/v1/platform/tenants/{other.TenantId}"))).Members);
        await HttpAssert.ProblemAsync(
            await platform.PostAsync($"/api/v1/platform/tenants/{tenant.TenantId}/members/{otherOwner.UserId}/reset-password", null),
            HttpStatusCode.NotFound, "not_found");
        await HttpAssert.ProblemAsync(
            await platform.PostAsync($"/api/v1/platform/tenants/{tenant.TenantId}/members/{Guid.NewGuid()}/reset-password", null),
            HttpStatusCode.NotFound, "not_found");
    }

    [Fact]
    public async Task Dashboard_lists_companies_with_plan_usage_and_summary()
    {
        var tenant = await fixture.RegisterTenantAsync(plan: SubscriptionPlans.Business);
        var enroll = await fixture.CreateTokenAsync(tenant);
        await fixture.EnrollAsync(enroll);

        using var platform = await fixture.CreatePlatformClientAsync();
        var list = await HttpAssert.OkAsync<PagedResult<PlatformTenantListItem>>(
            await platform.GetAsync($"/api/v1/platform/tenants?search={Uri.EscapeDataString(tenant.Slug)}"));
        var item = Assert.Single(list.Items);
        Assert.Equal(tenant.TenantId, item.Id);
        Assert.Equal(tenant.OwnerEmail, item.OwnerEmail);
        Assert.Equal(SubscriptionPlans.Business, item.Subscription!.PlanCode);
        Assert.Equal("Business", item.Subscription.PlanName);
        Assert.Equal(1, item.DeviceCount);
        Assert.Equal(1, item.MemberCount);

        var detail = await HttpAssert.OkAsync<PlatformTenantDetail>(await platform.GetAsync($"/api/v1/platform/tenants/{tenant.TenantId}"));
        Assert.Equal(1, detail.DeviceCount);
        Assert.False(Assert.Single(detail.Members).MustChangePassword);

        var summary = await HttpAssert.OkAsync<PlatformSummaryDto>(await platform.GetAsync("/api/v1/platform/summary"));
        Assert.True(summary.Companies >= 1);
        Assert.True(summary.Active >= 1);
        Assert.True(summary.Devices >= 1);

        var plans = await HttpAssert.OkAsync<List<PlanDto>>(await platform.GetAsync("/api/v1/platform/plans"));
        Assert.Contains(plans, p => p.Code == SubscriptionPlans.Trial && p.DefaultDays == SubscriptionPlans.DefaultTrialDays);

        // The company sees its own plan, but not the platform owner's internal notes.
        using var owner = fixture.CreateClient(tenant.Token);
        var own = await HttpAssert.OkAsync<TenantSubscriptionDto>(await owner.GetAsync("/api/v1/tenant/subscription"));
        Assert.Equal(SubscriptionPlans.Business, own.PlanCode);
        Assert.Equal(100, own.MaxDevices);
    }

    [Fact]
    public async Task Expired_cancelled_and_suspended_companies_are_cut_off_immediately_and_restored_on_renewal()
    {
        var tenant = await fixture.RegisterTenantAsync();
        using var platform = await fixture.CreatePlatformClientAsync();
        using var owner = fixture.CreateClient(tenant.Token);
        Assert.Equal(HttpStatusCode.OK, (await owner.GetAsync("/api/v1/branches")).StatusCode);

        async Task<PlatformTenantDetail> Put(SubscriptionStatus status, DateTimeOffset? expires, int grace = 0) =>
            await HttpAssert.OkAsync<PlatformTenantDetail>(await platform.PutAsJsonAsync(
                $"/api/v1/platform/tenants/{tenant.TenantId}/subscription",
                new UpdateSubscriptionRequest(SubscriptionPlans.Business, status, expires, grace, null, null, "test"), ApiFixture.Json));

        // Expired a day ago, no grace: blocked at once (the tenant cache is invalidated on change).
        var expired = await Put(SubscriptionStatus.Active, DateTimeOffset.UtcNow.AddDays(-1));
        Assert.Equal(SubscriptionState.Expired, expired.Subscription!.State);
        await HttpAssert.ProblemAsync(await owner.GetAsync("/api/v1/branches"), HttpStatusCode.Forbidden, "subscription_inactive");
        using var anonymous = fixture.CreateClient();
        await HttpAssert.ProblemAsync(
            await anonymous.PostAsJsonAsync("/api/v1/auth/login", new LoginRequest(tenant.OwnerEmail, tenant.OwnerPassword, null), ApiFixture.Json),
            HttpStatusCode.Forbidden, "subscription_inactive");

        // A grace period keeps a late renewal from cutting the company off.
        var grace = await Put(SubscriptionStatus.Active, DateTimeOffset.UtcNow.AddDays(-1), grace: 3);
        Assert.Equal(SubscriptionState.GracePeriod, grace.Subscription!.State);
        Assert.Equal(HttpStatusCode.OK, (await owner.GetAsync("/api/v1/branches")).StatusCode);

        // Renewal restores a lapsed company without a new token.
        await Put(SubscriptionStatus.Active, DateTimeOffset.UtcNow.AddDays(-10));
        Assert.Equal(HttpStatusCode.Forbidden, (await owner.GetAsync("/api/v1/branches")).StatusCode);
        var renewed = await Put(SubscriptionStatus.Active, DateTimeOffset.UtcNow.AddDays(30));
        Assert.Equal(SubscriptionState.Active, renewed.Subscription!.State);
        Assert.Equal(HttpStatusCode.OK, (await owner.GetAsync("/api/v1/branches")).StatusCode);

        // Cancelled means no access whatever the dates say.
        var canceled = await Put(SubscriptionStatus.Canceled, DateTimeOffset.UtcNow.AddDays(30));
        Assert.Equal(SubscriptionState.Canceled, canceled.Subscription!.State);
        await HttpAssert.ProblemAsync(await owner.GetAsync("/api/v1/branches"), HttpStatusCode.Forbidden, "subscription_inactive");
        await Put(SubscriptionStatus.Active, null);
        Assert.Equal(HttpStatusCode.OK, (await owner.GetAsync("/api/v1/branches")).StatusCode);

        // Suspension is separate from the subscription and also takes effect at once.
        await HttpAssert.OkAsync<PlatformTenantDetail>(await platform.PostAsync($"/api/v1/platform/tenants/{tenant.TenantId}/suspend", null));
        await HttpAssert.ProblemAsync(await owner.GetAsync("/api/v1/branches"), HttpStatusCode.Forbidden, "tenant_inactive");
        var reactivated = await HttpAssert.OkAsync<PlatformTenantDetail>(await platform.PostAsync($"/api/v1/platform/tenants/{tenant.TenantId}/reactivate", null));
        Assert.Equal(TenantStatus.Active, reactivated.Status);
        Assert.Equal(HttpStatusCode.OK, (await owner.GetAsync("/api/v1/branches")).StatusCode);
    }

    [Fact]
    public async Task Subscription_update_is_validated()
    {
        var tenant = await fixture.RegisterTenantAsync();
        using var platform = await fixture.CreatePlatformClientAsync();
        var invalid = await platform.PutAsJsonAsync($"/api/v1/platform/tenants/{tenant.TenantId}/subscription",
            new { planCode = "gold", status = "Active", graceDays = 999, maxDevices = 0, maxUsers = -1 }, ApiFixture.Json);
        var problem = await HttpAssert.ProblemAsync(invalid, HttpStatusCode.BadRequest, "validation_failed");
        foreach (var field in new[] { "planCode", "graceDays", "maxDevices", "maxUsers" })
        {
            Assert.True(problem.GetProperty("errors").TryGetProperty(field, out _), $"missing error for {field}: {problem}");
        }

        await HttpAssert.ProblemAsync(
            await platform.PutAsJsonAsync($"/api/v1/platform/tenants/{Guid.NewGuid()}/subscription",
                new UpdateSubscriptionRequest(SubscriptionPlans.Starter, SubscriptionStatus.Active, null, 3, null, null, null), ApiFixture.Json),
            HttpStatusCode.NotFound, "not_found");
    }

    [Fact]
    public async Task Plan_limits_cap_users_and_devices()
    {
        var tenant = await fixture.RegisterTenantAsync(plan: SubscriptionPlans.Custom, maxDevices: 1, maxUsers: 2);
        using var owner = fixture.CreateClient(tenant.Token);

        // Users: the owner already holds one of two seats.
        var added = await owner.PostAsJsonAsync("/api/v1/tenant/members",
            new AddMemberRequest($"second-{Guid.NewGuid():N}@example.test", "Second", "Passw0rd!Secure", TenantRole.Member), ApiFixture.Json);
        Assert.Equal(HttpStatusCode.Created, added.StatusCode);
        var third = await owner.PostAsJsonAsync("/api/v1/tenant/members",
            new AddMemberRequest($"third-{Guid.NewGuid():N}@example.test", "Third", "Passw0rd!Secure", TenantRole.Member), ApiFixture.Json);
        await HttpAssert.ProblemAsync(third, HttpStatusCode.Forbidden, "plan_limit_exceeded");

        // Devices: one seat; a second device is refused but re-enrolling the same hardware is not.
        var identity = DeviceTestKit.Identity();
        var first = await fixture.EnrollAsync(await fixture.CreateTokenAsync(tenant, maxUses: 5), identity);
        var secondToken = await fixture.CreateTokenAsync(tenant, maxUses: 5);
        using var key = System.Security.Cryptography.ECDsa.Create(System.Security.Cryptography.ECCurve.NamedCurves.nistP256);
        var refused = await fixture.PostEnrollAsync(secondToken, key, DeviceTestKit.Identity());
        await HttpAssert.ProblemAsync(refused, HttpStatusCode.Forbidden, "plan_limit_exceeded");

        var again = await fixture.EnrollAsync(secondToken, identity);
        Assert.True(again.Enrollment.ReEnrolled);
        Assert.Equal(first.DeviceId, again.DeviceId);

        // Raising the limit lets the second device in.
        using var platform = await fixture.CreatePlatformClientAsync();
        await HttpAssert.OkAsync<PlatformTenantDetail>(await platform.PutAsJsonAsync(
            $"/api/v1/platform/tenants/{tenant.TenantId}/subscription",
            new UpdateSubscriptionRequest(SubscriptionPlans.Custom, SubscriptionStatus.Active, null, 3, 5, 5, null), ApiFixture.Json));
        var admitted = await fixture.EnrollAsync(secondToken, DeviceTestKit.Identity());
        Assert.NotEqual(first.DeviceId, admitted.DeviceId);
    }

    [Fact]
    public async Task Every_change_is_audited_and_never_records_a_password()
    {
        var tenant = await fixture.RegisterTenantAsync();
        using var platform = await fixture.CreatePlatformClientAsync();
        var ownerId = Assert.Single((await HttpAssert.OkAsync<PlatformTenantDetail>(await platform.GetAsync($"/api/v1/platform/tenants/{tenant.TenantId}"))).Members).UserId;

        var reset = await HttpAssert.OkAsync<ResetPasswordResponse>(
            await platform.PostAsync($"/api/v1/platform/tenants/{tenant.TenantId}/members/{ownerId}/reset-password", null));
        await platform.PostAsync($"/api/v1/platform/tenants/{tenant.TenantId}/suspend", null);
        await platform.PostAsync($"/api/v1/platform/tenants/{tenant.TenantId}/reactivate", null);
        await platform.PutAsJsonAsync($"/api/v1/platform/tenants/{tenant.TenantId}/subscription",
            new UpdateSubscriptionRequest(SubscriptionPlans.Starter, SubscriptionStatus.Active, DateTimeOffset.UtcNow.AddDays(30), 3, null, null, "downgrade"), ApiFixture.Json);

        var body = await (await platform.GetAsync($"/api/v1/platform/audit?tenantId={tenant.TenantId}")).Content.ReadAsStringAsync();
        var audit = JsonSerializer.Deserialize<PagedResult<AuditEntryDto>>(body, ApiFixture.Json)!;
        var actions = audit.Items.Select(a => a.Action).ToList();
        foreach (var expected in new[]
        {
            PlatformAuditActions.TenantCreated,
            PlatformAuditActions.PasswordReset,
            PlatformAuditActions.TenantSuspended,
            PlatformAuditActions.TenantReactivated,
            PlatformAuditActions.SubscriptionChanged,
        })
        {
            Assert.Contains(expected, actions);
        }

        Assert.All(audit.Items, a => Assert.Equal(SolvixApiFactory.PlatformOwnerEmail, a.ActorEmail));
        Assert.DoesNotContain(reset.TemporaryPassword, body, StringComparison.Ordinal);
        Assert.Equal(tenant.OwnerEmail, audit.Items.Single(a => a.Action == PlatformAuditActions.PasswordReset).TargetEmail);

        // Newest first, and the trail is closed to company owners.
        Assert.Equal(PlatformAuditActions.SubscriptionChanged, audit.Items[0].Action);
        using var ownerClient = fixture.CreateClient(tenant.Token);
        Assert.Equal(HttpStatusCode.Forbidden, (await ownerClient.GetAsync("/api/v1/platform/audit")).StatusCode);
    }

    [Fact]
    public async Task Platform_owner_can_change_their_own_password()
    {
        // A throw-away platform owner so the shared one keeps its configured password for other tests.
        var email = $"admin-{Guid.NewGuid():N}@platform.test";
        var scope = fixture.Factory.Services.CreateAsyncScope();
        await using (scope)
        {
            var hasher = new Microsoft.AspNetCore.Identity.PasswordHasher<Solvix.Modules.Identity.Domain.User>();
            var user = Solvix.Modules.Identity.Domain.User.Create(email, "Second Owner", "pending");
            user.SetPasswordHash(hasher.HashPassword(user, "Initial-Passw0rd"));
            user.GrantPlatformAdmin();
            var db = scope.ServiceProvider.GetRequiredService<Solvix.SharedKernel.Tenancy.ITenantContextMutator>();
            using var platformScope = db.BeginPlatformScope();
            var context = scope.ServiceProvider.GetRequiredService<Solvix.SharedKernel.Persistence.ISolvixDbContext>();
            context.Set<Solvix.Modules.Identity.Domain.User>().Add(user);
            await context.SaveChangesAsync();
        }

        using var anonymous = fixture.CreateClient();
        var login = await HttpAssert.OkAsync<PlatformAuthResponse>(
            await anonymous.PostAsJsonAsync("/api/v1/platform/auth/login", new LoginRequest(email, "Initial-Passw0rd", null), ApiFixture.Json));
        using var admin = fixture.CreateClient(login.AccessToken);

        await HttpAssert.ProblemAsync(
            await admin.PostAsJsonAsync("/api/v1/platform/auth/change-password", new ChangePasswordRequest("Wrong-password-1", "Another-Passw0rd"), ApiFixture.Json),
            HttpStatusCode.BadRequest, "validation_failed");
        await HttpAssert.OkAsync<PlatformAuthResponse>(
            await admin.PostAsJsonAsync("/api/v1/platform/auth/change-password", new ChangePasswordRequest("Initial-Passw0rd", "Another-Passw0rd"), ApiFixture.Json));

        Assert.Equal(HttpStatusCode.Unauthorized,
            (await anonymous.PostAsJsonAsync("/api/v1/platform/auth/login", new LoginRequest(email, "Initial-Passw0rd", null), ApiFixture.Json)).StatusCode);
        Assert.Equal(HttpStatusCode.OK,
            (await anonymous.PostAsJsonAsync("/api/v1/platform/auth/login", new LoginRequest(email, "Another-Passw0rd", null), ApiFixture.Json)).StatusCode);

        // Deactivating the account revokes platform access immediately, even for a token that is still valid.
        await fixture.ExecutePlatformSqlAsync("UPDATE users SET is_platform_admin = false WHERE normalized_email = @e", ("e", email.ToUpperInvariant()));
        Assert.Equal(HttpStatusCode.Forbidden, (await admin.GetAsync("/api/v1/platform/summary")).StatusCode);
    }
}
