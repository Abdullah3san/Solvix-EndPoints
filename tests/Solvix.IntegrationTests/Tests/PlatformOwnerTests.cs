namespace Solvix.IntegrationTests.Tests;

using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Solvix.IntegrationTests.Fixtures;
using Solvix.Modules.Billing.Application;
using Solvix.Modules.Billing.Domain;
using Solvix.Modules.Identity.Application.Account;
using Solvix.Modules.Identity.Application.Audit;
using Solvix.Modules.Identity.Application.Auth;
using Solvix.Modules.Identity.Application.Platform;
using Solvix.Modules.Identity.Domain;
using Solvix.Modules.Tenancy.Application.Platform;
using Solvix.SharedKernel.Platform;
using Solvix.SharedKernel.Results;
using Solvix.SharedKernel.Tenancy;

/// <summary>
/// The owner console: only the platform owner adds companies, sets their subscription,
/// suspends them and resets passwords, and each of those takes effect at once.
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class PlatformOwnerTests(ApiFixture fixture)
{
    private const string NewPassword = "Brand-new-Passw0rd";

    private static string Company(Guid tenantId, string? action = null) =>
        $"/api/v1/platform/tenants/{tenantId}" + (action is null ? string.Empty : "/" + action);

    private static async Task<PlatformCompanyDto> GetCompanyAsync(HttpClient platform, Guid tenantId) =>
        await HttpAssert.OkAsync<PlatformCompanyDto>(await platform.GetAsync(Company(tenantId)));

    private static Task<HttpResponseMessage> LoginToConsoleAsync(HttpClient client, string email, string password, string? code = null, string? recoveryCode = null) =>
        client.PostAsJsonAsync("/api/v1/platform/auth/login", new PlatformLoginRequest(email, password, code, recoveryCode), ApiFixture.Json);

    [Fact]
    public async Task Companies_cannot_sign_up_by_themselves()
    {
        using var client = fixture.CreateClient();
        var response = await client.PostAsJsonAsync(
            "/api/v1/tenant/register",
            new { companyName = "Sneaky", ownerEmail = "x@example.test", ownerDisplayName = "X", ownerPassword = "Passw0rd!Secure" },
            ApiFixture.Json);
        Assert.True(response.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.MethodNotAllowed, response.StatusCode.ToString());
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/api/v1/tenant/slug-availability?slug=acme")).StatusCode);
    }

    [Fact]
    public async Task The_console_opens_for_the_platform_owner_only()
    {
        var tenant = await fixture.RegisterTenantAsync();
        using var anonymous = fixture.CreateClient();
        using var administrator = fixture.CreateClient(tenant.Token);
        using var operatorKey = fixture.OperatorClient();
        foreach (var path in new[] { "summary", "plans", "tenants", "audit", "auth/me", $"tenants/{tenant.TenantId}" })
        {
            Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync("/api/v1/platform/" + path)).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await administrator.GetAsync("/api/v1/platform/" + path)).StatusCode);
            Assert.Equal(HttpStatusCode.Unauthorized, (await operatorKey.GetAsync("/api/v1/platform/" + path)).StatusCode);
        }

        // The highest role inside a company does not help: not to create one, not to extend its own subscription.
        Assert.Equal(HttpStatusCode.Forbidden, (await administrator.PostAsJsonAsync(
            "/api/v1/platform/tenants", new CreateCompanyRequest("Mine", null, fixture.NewEmail(), "Me", ApiFixture.TrialTerms), ApiFixture.Json)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await administrator.PutAsJsonAsync(
            Company(tenant.TenantId, "subscription"), ApiFixture.TrialTerms, ApiFixture.Json)).StatusCode);
    }

    [Fact]
    public async Task The_owner_token_opens_nothing_inside_a_company()
    {
        var tenant = await fixture.RegisterTenantAsync();
        using var platform = await fixture.CreatePlatformClientAsync();
        platform.DefaultRequestHeaders.Add("X-Tenant-Id", tenant.TenantId.ToString());
        foreach (var path in new[] { "auth/me", "auth/workspaces", "tenant", "branches", "devices", "billing/subscription", "helpdesk/tickets", "security/audit-events" })
        {
            await HttpAssert.ProblemAsync(await platform.GetAsync("/api/v1/" + path), HttpStatusCode.Forbidden, "platform_account");
        }

        // Claiming to be the owner in a correctly signed token is not enough: it must match the account's credentials.
        foreach (var userId in new[] { tenant.OwnerUserId, Guid.NewGuid() })
        {
            using var forged = fixture.CreateClient(TestTokens.Mint(userId, tenant.TenantId, Guid.NewGuid(), extraClaims: new System.Security.Claims.Claim("padm", "0.0")));
            await HttpAssert.ProblemAsync(await forged.GetAsync("/api/v1/platform/summary"), HttpStatusCode.Unauthorized, "session_expired");
        }
    }

    [Fact]
    public async Task Console_sign_in_gives_the_same_answer_to_every_failure()
    {
        var tenant = await fixture.RegisterTenantAsync();
        using var client = fixture.CreateClient();
        var answers = new List<string?>();
        foreach (var (email, password) in new[]
        {
            (SolvixApiFactory.PlatformOwnerEmail, "Wrong-Passw0rd!"),
            (fixture.NewEmail("nobody"), "Wrong-Passw0rd!"),

            // A company account with its correct password: neither let in nor confirmed.
            (tenant.OwnerEmail, tenant.OwnerPassword),
        })
        {
            var problem = await HttpAssert.ProblemAsync(await LoginToConsoleAsync(client, email, password), HttpStatusCode.Unauthorized, "invalid_credentials");
            answers.Add(problem.GetProperty("detail").GetString());
        }

        Assert.Single(answers.Distinct());

        // Failing here does not use up the company account's own sign-in attempts.
        for (var i = 0; i < 6; i++)
        {
            await LoginToConsoleAsync(client, tenant.OwnerEmail, "Wrong-Passw0rd!");
        }

        await fixture.LoginAsync(tenant.OwnerEmail, tenant.OwnerPassword);
    }

    [Fact]
    public async Task Guessing_the_owner_password_locks_the_account()
    {
        var owner = await fixture.CreatePlatformOwnerAsync();
        using var client = fixture.CreateClient();
        for (var i = 0; i < 5; i++)
        {
            await HttpAssert.ProblemAsync(await LoginToConsoleAsync(client, owner.OwnerEmail, "Wrong-Passw0rd!"), HttpStatusCode.Unauthorized, "invalid_credentials");
        }

        await HttpAssert.ProblemAsync(await LoginToConsoleAsync(client, owner.OwnerEmail, owner.OwnerPassword), HttpStatusCode.Unauthorized, "invalid_credentials");
        await fixture.Emails.WaitForAsync(owner.OwnerEmail, "temporarily locked");
    }

    [Fact]
    public async Task An_owner_with_a_second_factor_needs_it_for_the_console_too()
    {
        var owner = await fixture.CreatePlatformOwnerAsync();
        using var inCompany = fixture.CreateClient(owner.Token);
        var setup = await HttpAssert.OkAsync<MfaSetupDto>(
            await inCompany.PostAsJsonAsync("/api/v1/auth/mfa/totp/setup", new PasswordConfirmationRequest(owner.OwnerPassword), ApiFixture.Json));
        var before = await fixture.PlatformLoginAsync(owner.OwnerEmail, owner.OwnerPassword);
        var authenticator = new Authenticator(setup.Secret);
        var codes = await HttpAssert.OkAsync<RecoveryCodesDto>(
            await inCompany.PostAsJsonAsync("/api/v1/auth/mfa/totp/confirm", new MfaConfirmRequest(await authenticator.NextCodeAsync()), ApiFixture.Json));

        // Turning it on ends console sessions that were opened with the password alone.
        using var stale = fixture.CreateClient(before);
        await HttpAssert.ProblemAsync(await stale.GetAsync("/api/v1/platform/summary"), HttpStatusCode.Unauthorized, "session_expired");

        using var client = fixture.CreateClient();
        var first = await HttpAssert.OkAsync<PlatformLoginResponse>(await LoginToConsoleAsync(client, owner.OwnerEmail, owner.OwnerPassword));
        Assert.True(first.MfaRequired);
        Assert.Null(first.Session);

        await HttpAssert.ProblemAsync(await LoginToConsoleAsync(client, owner.OwnerEmail, owner.OwnerPassword, authenticator.WrongCode()), HttpStatusCode.Unauthorized, "mfa_code_invalid");
        var code = await authenticator.NextCodeAsync();
        var second = await HttpAssert.OkAsync<PlatformLoginResponse>(await LoginToConsoleAsync(client, owner.OwnerEmail, owner.OwnerPassword, code));
        Assert.NotNull(second.Session);

        // Every code works once, recovery codes included.
        await HttpAssert.ProblemAsync(await LoginToConsoleAsync(client, owner.OwnerEmail, owner.OwnerPassword, code), HttpStatusCode.Unauthorized, "mfa_code_invalid");
        var recovery = codes.RecoveryCodes[0];
        await HttpAssert.OkAsync<PlatformLoginResponse>(await LoginToConsoleAsync(client, owner.OwnerEmail, owner.OwnerPassword, recoveryCode: recovery));
        await HttpAssert.ProblemAsync(await LoginToConsoleAsync(client, owner.OwnerEmail, owner.OwnerPassword, recoveryCode: recovery), HttpStatusCode.Unauthorized, "mfa_code_invalid");
    }

    [Fact]
    public async Task Changing_the_owner_password_ends_every_other_console_session()
    {
        var owner = await fixture.CreatePlatformOwnerAsync();
        using var client = fixture.CreateClient(await fixture.PlatformLoginAsync(owner.OwnerEmail, owner.OwnerPassword));
        using var elsewhere = fixture.CreateClient(await fixture.PlatformLoginAsync(owner.OwnerEmail, owner.OwnerPassword));

        await HttpAssert.ProblemAsync(
            await client.PostAsJsonAsync("/api/v1/platform/auth/change-password", new ChangePasswordRequest("Wrong-Passw0rd!", NewPassword), ApiFixture.Json),
            HttpStatusCode.BadRequest, "validation_failed");
        await HttpAssert.ProblemAsync(
            await client.PostAsJsonAsync("/api/v1/platform/auth/change-password", new ChangePasswordRequest(owner.OwnerPassword, "short"), ApiFixture.Json),
            HttpStatusCode.BadRequest, "validation_failed");
        var session = await HttpAssert.OkAsync<PlatformSessionDto>(
            await client.PostAsJsonAsync("/api/v1/platform/auth/change-password", new ChangePasswordRequest(owner.OwnerPassword, NewPassword), ApiFixture.Json));

        await HttpAssert.ProblemAsync(await elsewhere.GetAsync("/api/v1/platform/summary"), HttpStatusCode.Unauthorized, "session_expired");
        using var renewed = fixture.CreateClient(session.AccessToken);
        Assert.Equal(owner.OwnerEmail, (await HttpAssert.OkAsync<UserDto>(await renewed.GetAsync("/api/v1/platform/auth/me"))).Email);

        // Losing the role takes effect on the next request, not when the token runs out.
        await fixture.ExecuteAsOwnerAsync("UPDATE users SET is_platform_admin = false WHERE id = @id", ("id", owner.OwnerUserId));
        await HttpAssert.ProblemAsync(await renewed.GetAsync("/api/v1/platform/summary"), HttpStatusCode.Unauthorized, "session_expired");
    }

    [Fact]
    public async Task Creating_a_company_validates_input_and_rejects_duplicates()
    {
        var existing = await fixture.RegisterTenantAsync();
        using var platform = await fixture.CreatePlatformClientAsync();

        var invalid = await platform.PostAsJsonAsync(
            "/api/v1/platform/tenants",
            new { companyName = "", slug = "bad slug", ownerEmail = "not-an-email", ownerDisplayName = "", subscription = new { planCode = "", isTrial = false, interval = "Monthly", deviceLimit = 0 } },
            ApiFixture.Json);
        var errors = (await HttpAssert.ProblemAsync(invalid, HttpStatusCode.BadRequest, "validation_failed")).GetProperty("errors");
        foreach (var field in new[] { "companyName", "slug", "ownerEmail", "ownerDisplayName", "subscription.planCode", "subscription.deviceLimit" })
        {
            Assert.True(errors.EnumerateObject().Any(e => string.Equals(e.Name, field, StringComparison.OrdinalIgnoreCase)), $"missing error for {field}: {errors}");
        }

        Task<HttpResponseMessage> Create(string? slug, string email, SubscriptionTerms? terms = null) => platform.PostAsJsonAsync(
            "/api/v1/platform/tenants", new CreateCompanyRequest("Y", slug, email, "Y", terms ?? ApiFixture.TrialTerms), ApiFixture.Json);

        await HttpAssert.ProblemAsync(await Create(existing.Slug, fixture.NewEmail()), HttpStatusCode.Conflict, "slug_taken");
        await HttpAssert.ProblemAsync(await Create(null, existing.OwnerEmail.ToUpperInvariant()), HttpStatusCode.Conflict, "email_taken");

        // Bad terms create nothing: the same address can be used right after.
        var email = fixture.NewEmail();
        await HttpAssert.ProblemAsync(await Create(null, email, ApiFixture.TrialTerms with { PlanCode = "nope" }), HttpStatusCode.NotFound, "not_found");
        await HttpAssert.ProblemAsync(await Create(null, email, ApiFixture.TrialTerms with { PlanCode = "enterprise" }), HttpStatusCode.BadRequest, "validation_failed");
        await HttpAssert.ProblemAsync(await Create(null, email, ApiFixture.TrialTerms with { PeriodEndUtc = DateTimeOffset.UtcNow.AddDays(-1) }), HttpStatusCode.BadRequest, "validation_failed");
        await HttpAssert.OkAsync<CreateCompanyResponse>(await Create($"ok-{Guid.NewGuid():N}"[..16], email), HttpStatusCode.Created);

        Assert.False((await HttpAssert.OkAsync<SlugAvailabilityResponse>(await platform.GetAsync($"/api/v1/platform/tenants/slug-availability?slug={existing.Slug}"))).IsAvailable);
        Assert.True((await HttpAssert.OkAsync<SlugAvailabilityResponse>(await platform.GetAsync($"/api/v1/platform/tenants/slug-availability?slug=free-{Guid.NewGuid():N}"[..80]))).IsAvailable);
    }

    [Fact]
    public async Task A_new_administrator_replaces_the_temporary_password_before_anything_else()
    {
        var created = await fixture.CreateCompanyAsync("Onboarding Co");
        Assert.Equal(SubscriptionStatus.Trialing, created.Company.Subscription!.Status);
        Assert.InRange((created.Company.Subscription.TrialEndsAtUtc!.Value - DateTimeOffset.UtcNow).TotalDays, 13, 14);
        var member = Assert.Single(created.Company.Members);
        Assert.True(member.MustChangePassword);
        Assert.Equal([SystemRoles.SuperAdministrator.Name], member.Roles);

        // No confirmation e-mail stands in the way, and the password is not in any mail or in the database.
        var auth = await fixture.LoginAsync(created.OwnerEmail, created.TemporaryPassword);
        using var client = fixture.CreateClient(auth.AccessToken);
        Assert.Equal(0, fixture.Emails.Count(created.OwnerEmail, string.Empty));

        // Blocked whatever the endpoint's own rule is: permission, any member, billing, or the live connection.
        foreach (var path in new[] { "api/v1/branches", "api/v1/tenant", "api/v1/tenant/overview", "api/v1/my-assets", "api/v1/helpdesk/tickets", "api/v1/billing/subscription", "api/v1/auth/sessions" })
        {
            await HttpAssert.ProblemAsync(await client.GetAsync("/" + path), HttpStatusCode.Forbidden, "password_change_required");
        }

        await HttpAssert.ProblemAsync(await client.PostAsync("/hubs/monitoring/negotiate?negotiateVersion=1", null), HttpStatusCode.Forbidden, "password_change_required");
        Assert.True((await HttpAssert.OkAsync<CurrentUserDto>(await client.GetAsync("/api/v1/auth/me"))).PasswordChangeRequired);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/v1/auth/me/password-rules")).StatusCode);

        // Keeping the temporary password is not a change.
        await HttpAssert.ProblemAsync(
            await client.PostAsJsonAsync("/api/v1/auth/change-password", new ChangePasswordRequest(created.TemporaryPassword, created.TemporaryPassword), ApiFixture.Json),
            HttpStatusCode.BadRequest, "validation_failed");
        Assert.Equal(HttpStatusCode.NoContent, (await client.PostAsJsonAsync(
            "/api/v1/auth/change-password", new ChangePasswordRequest(created.TemporaryPassword, NewPassword), ApiFixture.Json)).StatusCode);

        // The same session is free at once; the temporary password is dead.
        Assert.False((await HttpAssert.OkAsync<CurrentUserDto>(await client.GetAsync("/api/v1/auth/me"))).PasswordChangeRequired);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/v1/branches")).StatusCode);
        await HttpAssert.ProblemAsync(await fixture.TryLoginAsync(created.OwnerEmail, created.TemporaryPassword), HttpStatusCode.Unauthorized, "invalid_credentials");
        await fixture.LoginAsync(created.OwnerEmail, NewPassword);
    }

    [Fact]
    public async Task Resetting_a_password_signs_the_person_out_everywhere_and_forces_a_change()
    {
        var tenant = await fixture.RegisterTenantAsync();
        var other = await fixture.RegisterTenantAsync();
        var member = await fixture.AddMemberAsync(tenant, SystemRoles.TenantAdministrator.Name);
        using var platform = await fixture.CreatePlatformClientAsync();

        // Locked out on top of having forgotten the password: the usual reason to call.
        for (var i = 0; i < 5; i++)
        {
            await fixture.TryLoginAsync(member.Email, "Wrong-Passw0rd!");
        }

        var response = await platform.PostAsync(Company(tenant.TenantId, $"members/{member.UserId}/reset-password"), null);
        Assert.True(response.Headers.CacheControl?.NoStore);
        var reset = await HttpAssert.OkAsync<ResetPasswordResponse>(response);
        Assert.Equal(member.Email, reset.Email);
        Assert.Equal(1, reset.CompanyCount);

        using var before = fixture.CreateClient(member.Token);
        await HttpAssert.ProblemAsync(await before.GetAsync("/api/v1/auth/me"), HttpStatusCode.Unauthorized, "session_expired");
        await HttpAssert.ProblemAsync(await fixture.TryLoginAsync(member.Email, member.Password), HttpStatusCode.Unauthorized, "invalid_credentials");
        var auth = await fixture.LoginAsync(member.Email, reset.TemporaryPassword);
        using var client = fixture.CreateClient(auth.AccessToken);
        await HttpAssert.ProblemAsync(await client.GetAsync("/api/v1/branches"), HttpStatusCode.Forbidden, "password_change_required");

        // The person is told by e-mail, without the password.
        var mail = await fixture.Emails.WaitForAsync(member.Email, "password was reset");
        Assert.DoesNotContain(reset.TemporaryPassword, mail.TextBody + mail.HtmlBody, StringComparison.Ordinal);

        // Going back to the replaced password is refused.
        await HttpAssert.ProblemAsync(
            await client.PostAsJsonAsync("/api/v1/auth/change-password", new ChangePasswordRequest(reset.TemporaryPassword, member.Password), ApiFixture.Json),
            HttpStatusCode.BadRequest, "validation_failed");

        // Only through a company the person belongs to; an unknown company or person is simply not found.
        await HttpAssert.ProblemAsync(await platform.PostAsync(Company(tenant.TenantId, $"members/{other.OwnerUserId}/reset-password"), null), HttpStatusCode.NotFound, "not_found");
        await HttpAssert.ProblemAsync(await platform.PostAsync(Company(Guid.NewGuid(), $"members/{member.UserId}/reset-password"), null), HttpStatusCode.NotFound, "not_found");
        await fixture.LoginAsync(other.OwnerEmail, other.OwnerPassword);

        // A platform owner who is also a member of the company keeps control of the own password.
        var admin = await fixture.CreatePlatformOwnerAsync();
        await HttpAssert.ProblemAsync(await platform.PostAsync(Company(admin.TenantId, $"members/{admin.OwnerUserId}/reset-password"), null), HttpStatusCode.Forbidden, "platform_account");
    }

    [Fact]
    public async Task Ending_a_subscription_leaves_only_billing_and_the_own_account_open()
    {
        var tenant = await fixture.RegisterTenantAsync();
        var device = await fixture.EnrollNewDeviceAsync(tenant);
        using var platform = await fixture.CreatePlatformClientAsync();
        using var client = fixture.CreateClient(tenant.Token);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/v1/branches")).StatusCode);

        var ended = await HttpAssert.OkAsync<PlatformCompanyDto>(await platform.PostAsync(Company(tenant.TenantId, "subscription/end"), null));
        Assert.Equal(SubscriptionStatus.Cancelled, ended.Subscription!.Status);

        // The next request is refused, whatever the endpoint's own rule is.
        foreach (var path in new[] { "api/v1/branches", "api/v1/devices", "api/v1/tenant", "api/v1/my-assets", "api/v1/helpdesk/tickets", "api/v1/invitations" })
        {
            await HttpAssert.ProblemAsync(await client.GetAsync("/" + path), HttpStatusCode.Forbidden, "subscription_inactive");
        }

        await HttpAssert.ProblemAsync(await client.PostAsync("/hubs/monitoring/negotiate?negotiateVersion=1", null), HttpStatusCode.Forbidden, "subscription_inactive");

        // Signing in, the own account and billing keep working, so the company can come back by itself.
        var auth = await fixture.LoginAsync(tenant.OwnerEmail, tenant.OwnerPassword);
        using var again = fixture.CreateClient(auth.AccessToken);
        Assert.True((await HttpAssert.OkAsync<CurrentUserDto>(await again.GetAsync("/api/v1/auth/me"))).SubscriptionInactive);
        foreach (var path in new[] { "auth/sessions", "auth/mfa", "billing/plans", "billing/subscription", "billing/usage", "billing/invoices" })
        {
            Assert.Equal(HttpStatusCode.OK, (await again.GetAsync("/api/v1/" + path)).StatusCode);
        }

        // Devices keep reporting: nothing is lost while a payment is late.
        using var agent = fixture.CreateDeviceClient(device.Certificate);
        Assert.Equal(HttpStatusCode.OK, (await agent.HeartbeatAsync()).StatusCode);

        // The company orders a plan; the owner records the bank transfer; the product opens at once.
        var order = await HttpAssert.OkAsync<ChangePlanResult>(
            await again.PostAsJsonAsync("/api/v1/billing/subscription/change", new ChangePlanRequest("business", BillingInterval.Monthly), ApiFixture.Json));
        var invoice = Assert.Single(await HttpAssert.OkAsync<List<InvoiceDto>>(await platform.GetAsync(Company(tenant.TenantId, "invoices"))));
        Assert.Equal(order.Invoice!.Id, invoice.Id);
        Assert.Equal(HttpStatusCode.Forbidden, (await again.GetAsync("/api/v1/branches")).StatusCode);
        var paid = await HttpAssert.OkAsync<InvoiceDto>(
            await platform.PostAsJsonAsync(Company(tenant.TenantId, $"invoices/{invoice.Id}/mark-paid"), new OperatorMarkPaidRequest("transfer-42"), ApiFixture.Json));
        Assert.Equal(InvoiceStatus.Paid, paid.Status);
        Assert.Equal(HttpStatusCode.OK, (await again.GetAsync("/api/v1/branches")).StatusCode);
        Assert.False((await HttpAssert.OkAsync<CurrentUserDto>(await again.GetAsync("/api/v1/auth/me"))).SubscriptionInactive);
    }

    [Fact]
    public async Task New_terms_apply_at_once_and_bring_back_an_ended_subscription()
    {
        var tenant = await fixture.RegisterTenantAsync();
        using var platform = await fixture.CreatePlatformClientAsync();
        using var client = fixture.CreateClient(tenant.Token);

        // A trial that ran out yesterday: no job has to notice.
        await fixture.SetSubscriptionAsync("trial_ends_at_utc = now() - interval '1 day', current_period_end_utc = now() - interval '1 day'", tenant.TenantId);
        await HttpAssert.ProblemAsync(await client.GetAsync("/api/v1/branches"), HttpStatusCode.Forbidden, "subscription_inactive");
        Assert.Equal(SubscriptionStatus.Expired, (await GetCompanyAsync(platform, tenant.TenantId)).Subscription!.Status);

        async Task<SubscriptionDto> SetAsync(SubscriptionTerms terms) => (await HttpAssert.OkAsync<PlatformCompanyDto>(
            await platform.PutAsJsonAsync(Company(tenant.TenantId, "subscription"), terms, ApiFixture.Json))).Subscription!;

        // Extended trial.
        var trialEnd = DateTimeOffset.UtcNow.AddDays(30);
        var trial = await SetAsync(ApiFixture.TrialTerms with { DeviceLimit = 7, PeriodEndUtc = trialEnd });
        Assert.Equal((SubscriptionStatus.Trialing, 7, 0L), (trial.Status, trial.DeviceLimit, trial.UnitPriceMinor));
        Assert.Equal(trialEnd, trial.TrialEndsAtUtc!.Value, TimeSpan.FromSeconds(1));
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/v1/branches")).StatusCode);

        // Paid yearly at the plan's own price and limit.
        var yearly = await SetAsync(new SubscriptionTerms("business", false, BillingInterval.Annual, null, null, null));
        Assert.Equal((SubscriptionStatus.Active, 75, 129000L), (yearly.Status, yearly.DeviceLimit, yearly.UnitPriceMinor));
        Assert.Null(yearly.TrialEndsAtUtc);
        Assert.InRange((yearly.CurrentPeriodEndUtc - DateTimeOffset.UtcNow).TotalDays, 364, 366);

        // Negotiated, on the plan customers cannot pick. It needs its limit spelled out.
        await HttpAssert.ProblemAsync(
            await platform.PutAsJsonAsync(Company(tenant.TenantId, "subscription"), new SubscriptionTerms("enterprise", false, BillingInterval.Monthly, null, 10000, null), ApiFixture.Json),
            HttpStatusCode.BadRequest, "validation_failed");
        var custom = await SetAsync(new SubscriptionTerms("enterprise", false, BillingInterval.Monthly, 500, 10000, DateTimeOffset.UtcNow.AddDays(90)));
        Assert.Equal((SubscriptionStatus.Active, 500, 10000L), (custom.Status, custom.DeviceLimit, custom.UnitPriceMinor));

        await HttpAssert.ProblemAsync(
            await platform.PutAsJsonAsync(Company(Guid.NewGuid(), "subscription"), ApiFixture.TrialTerms, ApiFixture.Json),
            HttpStatusCode.NotFound, "not_found");
    }

    [Fact]
    public async Task Suspending_a_company_shuts_out_people_and_devices_until_it_is_reactivated()
    {
        var tenant = await fixture.RegisterTenantAsync();
        var untouched = await fixture.RegisterTenantAsync();
        var device = await fixture.EnrollNewDeviceAsync(tenant);
        using var platform = await fixture.CreatePlatformClientAsync();
        using var client = fixture.CreateClient(tenant.Token);
        using var agent = fixture.CreateDeviceClient(device.Certificate);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/v1/branches")).StatusCode);

        var suspended = await HttpAssert.OkAsync<PlatformCompanyDto>(await platform.PostAsync(Company(tenant.TenantId, "suspend"), null));
        Assert.Equal(TenantStatus.Suspended, suspended.Status);
        Assert.NotNull(suspended.SuspendedAtUtc);
        await HttpAssert.ProblemAsync(await client.GetAsync("/api/v1/branches"), HttpStatusCode.Forbidden, "tenant_inactive");
        await HttpAssert.ProblemAsync(await client.GetAsync("/api/v1/billing/subscription"), HttpStatusCode.Forbidden, "tenant_inactive");
        Assert.False((await fixture.TryLoginAsync(tenant.OwnerEmail, tenant.OwnerPassword)).IsSuccessStatusCode);
        Assert.False((await agent.HeartbeatAsync()).IsSuccessStatusCode);

        using var otherClient = fixture.CreateClient(untouched.Token);
        Assert.Equal(HttpStatusCode.OK, (await otherClient.GetAsync("/api/v1/branches")).StatusCode);

        var reactivated = await HttpAssert.OkAsync<PlatformCompanyDto>(await platform.PostAsync(Company(tenant.TenantId, "reactivate"), null));
        Assert.Equal(TenantStatus.Active, reactivated.Status);
        Assert.Equal(1, reactivated.DeviceCount);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/v1/branches")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await agent.HeartbeatAsync()).StatusCode);
    }

    [Fact]
    public async Task The_console_lists_companies_with_their_plan_people_and_devices()
    {
        var tenant = await fixture.RegisterTenantAsync();
        await fixture.AddMemberAsync(tenant, SystemRoles.TenantAdministrator.Name);
        await fixture.EnrollNewDeviceAsync(tenant);
        using var platform = await fixture.CreatePlatformClientAsync();

        var list = await HttpAssert.OkAsync<PagedResult<PlatformCompanyListItem>>(await platform.GetAsync($"/api/v1/platform/tenants?search={tenant.Slug.ToUpperInvariant()}"));
        var item = Assert.Single(list.Items);
        Assert.Equal((tenant.TenantId, tenant.OwnerEmail, 1, 2), (item.Id, item.OwnerEmail, item.DeviceCount, item.MemberCount));
        Assert.Equal(("starter", SubscriptionStatus.Trialing), (item.Subscription!.PlanCode, item.Subscription.Status));

        // Wildcards in the search box are plain text.
        Assert.Empty((await HttpAssert.OkAsync<PagedResult<PlatformCompanyListItem>>(await platform.GetAsync("/api/v1/platform/tenants?search=%25_%25"))).Items);

        var company = await GetCompanyAsync(platform, tenant.TenantId);
        Assert.Equal(2, company.Members.Count);
        Assert.All(company.Members, m => Assert.Equal((true, false, 1), (m.IsActive, m.MustChangePassword, m.CompanyCount)));
        await HttpAssert.ProblemAsync(await platform.GetAsync(Company(Guid.NewGuid())), HttpStatusCode.NotFound, "not_found");

        var summary = await HttpAssert.OkAsync<PlatformSummaryDto>(await platform.GetAsync("/api/v1/platform/summary"));
        Assert.True(summary.Companies >= 1 && summary.OnTrial >= 1 && summary.Devices >= 1, summary.ToString());
        Assert.Equal(summary.Companies, summary.Active + summary.OnTrial + summary.PastDue + summary.Ended);

        var plans = await HttpAssert.OkAsync<List<PlanDto>>(await platform.GetAsync("/api/v1/platform/plans"));
        Assert.Contains(plans, p => p is { Code: "enterprise", IsCustom: true });
    }

    [Fact]
    public async Task Every_change_is_recorded_without_the_password()
    {
        var created = await fixture.CreateCompanyAsync();
        var tenantId = created.Company.Id;
        var userId = Assert.Single(created.Company.Members).UserId;
        using var platform = await fixture.CreatePlatformClientAsync();
        var reset = await HttpAssert.OkAsync<ResetPasswordResponse>(await platform.PostAsync(Company(tenantId, $"members/{userId}/reset-password"), null));
        await platform.PostAsync(Company(tenantId, "suspend"), null);
        await platform.PostAsync(Company(tenantId, "suspend"), null); // repeating it is not a second event
        await platform.PostAsync(Company(tenantId, "reactivate"), null);
        await platform.PutAsJsonAsync(Company(tenantId, "subscription"), new SubscriptionTerms("business", false, BillingInterval.Monthly, null, null, null), ApiFixture.Json);
        await platform.PostAsync(Company(tenantId, "subscription/end"), null);

        var body = await (await platform.GetAsync($"/api/v1/platform/audit?tenantId={tenantId}")).Content.ReadAsStringAsync();
        var audit = JsonSerializer.Deserialize<PagedResult<PlatformAuditEntryDto>>(body, ApiFixture.Json)!;
        Assert.Equal(
            [
                PlatformAuditActions.SubscriptionEnded,
                PlatformAuditActions.SubscriptionChanged,
                PlatformAuditActions.CompanyReactivated,
                PlatformAuditActions.CompanySuspended,
                PlatformAuditActions.MemberPasswordReset,
                PlatformAuditActions.CompanyCreated,
            ],
            audit.Items.Select(a => a.Action));
        Assert.All(audit.Items, a => Assert.Equal((SolvixApiFactory.PlatformOwnerEmail, created.Company.Name), (a.ActorEmail, a.CompanyName)));
        Assert.Equal(created.OwnerEmail, audit.Items[4].TargetEmail);
        Assert.DoesNotContain(reset.TemporaryPassword, body, StringComparison.Ordinal);
        Assert.DoesNotContain(created.TemporaryPassword, body, StringComparison.Ordinal);

        // Sign-ins to the console are in the overall list, which holds nothing but the owner's own events.
        using var anonymous = fixture.CreateClient();
        await LoginToConsoleAsync(anonymous, SolvixApiFactory.PlatformOwnerEmail, "Wrong-Passw0rd!");
        await fixture.PlatformLoginAsync(SolvixApiFactory.PlatformOwnerEmail, SolvixApiFactory.PlatformOwnerPassword);
        var all = await HttpAssert.OkAsync<PagedResult<PlatformAuditEntryDto>>(await platform.GetAsync("/api/v1/platform/audit?pageSize=200"));
        Assert.All(all.Items, a => Assert.StartsWith(PlatformAuditActions.Prefix, a.Action, StringComparison.Ordinal));
        Assert.Contains(all.Items, a => a.Action == PlatformAuditActions.LoginFailed && a.Outcome == AuditOutcome.Failure);
        Assert.Contains(all.Items, a => a.Action == PlatformAuditActions.LoginSucceeded);
    }

    [Fact]
    public async Task A_company_sees_what_the_owner_changed_but_not_where_from()
    {
        var tenant = await fixture.RegisterTenantAsync();
        // The in-memory test server has no client address, so both events are written with one directly.
        foreach (var type in new[] { PlatformAuditActions.CompanySuspended, AuditEvents.LoginFailed })
        {
            await fixture.ExecuteAsOwnerAsync(
                """
                INSERT INTO auth_audit_events (id, tenant_id, occurred_at_utc, event_type, outcome, ip_address, user_agent)
                SELECT gen_random_uuid(), tenant_id, now(), @type, outcome, '203.0.113.77', 'Browser/1.0' FROM auth_audit_events WHERE tenant_id = @tenant LIMIT 1
                """,
                ("type", type),
                ("tenant", tenant.TenantId));
        }

        using var company = fixture.CreateClient(tenant.Token);
        async Task<IReadOnlyList<AuditEventDto>> EventsAsync(string query) =>
            (await HttpAssert.OkAsync<PagedResult<AuditEventDto>>(await company.GetAsync($"/api/v1/security/audit-events?{query}"))).Items;

        var suspended = Assert.Single(await EventsAsync($"eventType={PlatformAuditActions.CompanySuspended}"));
        Assert.Equal((null, null), (suspended.IpAddress, suspended.UserAgent));
        // Searching for the address finds only the company's own event, which keeps it.
        var own = Assert.Single(await EventsAsync("search=203.0.113.77"));
        Assert.Equal((AuditEvents.LoginFailed, "203.0.113.77", "Browser/1.0"), (own.EventType, own.IpAddress, own.UserAgent));
    }

    [Fact]
    public async Task Changes_made_with_the_operator_key_are_recorded_too()
    {
        var tenant = await fixture.RegisterTenantAsync();
        await fixture.SetDeviceLimitAsync(tenant, 12);
        using var platform = await fixture.CreatePlatformClientAsync();
        var audit = await HttpAssert.OkAsync<PagedResult<PlatformAuditEntryDto>>(await platform.GetAsync($"/api/v1/platform/audit?tenantId={tenant.TenantId}"));
        var entry = Assert.Single(audit.Items, a => a.Action == PlatformAuditActions.SubscriptionChanged);
        Assert.Null(entry.ActorEmail);
        Assert.Contains("12 devices", entry.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_configured_owner_is_created_once_and_an_existing_account_keeps_its_password()
    {
        var account = await fixture.RegisterTenantAsync();
        SolvixApiFactory Host(string email, string password) => new(
            fixture.Database,
            fixture.RedisConnection,
            $"solvix-test-{Guid.NewGuid():N}:",
            extraSettings: new Dictionary<string, string> { ["Solvix__Platform__OwnerEmail"] = email, ["Solvix__Platform__OwnerPassword"] = password });

        // A password anyone could guess stops the server from starting instead of being accepted.
        await using (var weak = Host(fixture.NewEmail("weak"), "password"))
        {
            var error = Assert.ThrowsAny<Exception>(() => weak.CreateClient());
            Assert.Contains("OwnerPassword", error.ToString(), StringComparison.Ordinal);
        }

        await using (var host = Host(account.OwnerEmail, "Ignored-Passw0rd!"))
        {
            using var client = host.CreateClient();
            Assert.Equal(HttpStatusCode.Unauthorized, (await LoginToConsoleAsync(client, account.OwnerEmail, "Ignored-Passw0rd!")).StatusCode);
            Assert.Equal(HttpStatusCode.OK, (await LoginToConsoleAsync(client, account.OwnerEmail, account.OwnerPassword)).StatusCode);
        }
    }
}
