namespace Solvix.IntegrationTests.Fixtures;

using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Npgsql;
using Solvix.Modules.Billing.Application;
using Solvix.Modules.Billing.Domain;
using Solvix.Modules.Identity.Application.Account;
using Solvix.Modules.Identity.Application.Auth;
using Solvix.Modules.Identity.Application.Invitations;
using Solvix.Modules.Identity.Application.Platform;
using Solvix.Modules.Identity.Application.Roles;
using Solvix.Modules.Tenancy.Application.Platform;

/// <summary>Shared, sequentially-used API + database for the whole integration run.</summary>
public sealed class ApiFixture : IAsyncLifetime
{
    public const string DefaultPassword = "Passw0rd!Secure";

    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
    };

    /// <summary>The terms most test companies start with: a standard trial of the smallest plan.</summary>
    public static readonly SubscriptionTerms TrialTerms = new("starter", IsTrial: true, BillingInterval.Monthly, null, null, null);

    private Lazy<Task<string>> _platformToken;
    private PostgresTestDatabase? _database;
    private int _counter;

    public ApiFixture()
    {
        _platformToken = NewPlatformToken();
    }

    public SolvixApiFactory Factory { get; private set; } = null!;

    public PostgresTestDatabase Database => _database!;

    public CapturingEmailSender Emails { get; } = new();

    public string RedisConnection { get; } = Environment.GetEnvironmentVariable("SOLVIX_TEST_REDIS") ?? "localhost:6379";

    public async Task InitializeAsync()
    {
        _database = await PostgresTestDatabase.CreateAsync();
        Factory = new SolvixApiFactory(_database, RedisConnection, $"solvix-test-{Guid.NewGuid():N}:", Emails);
        // Forces host start-up (and therefore MigrateOnStartup).
        using var client = Factory.CreateClient();
    }

    public async Task DisposeAsync()
    {
        await Factory.DisposeAsync();
        if (_database is not null)
        {
            await _database.DisposeAsync();
        }
    }

    public HttpClient CreateClient(string? accessToken = null) => CreateClient(Factory, accessToken);

    /// <summary>Client for a specific host (e.g. one started with different settings).</summary>
    public static HttpClient CreateClient(Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactory<Program> factory, string? accessToken = null)
    {
        ArgumentNullException.ThrowIfNull(factory);
        var client = factory.CreateClient();
        if (accessToken is not null)
        {
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        }

        return client;
    }

    public string NewEmail(string prefix = "user") => $"{prefix}-{Interlocked.Increment(ref _counter)}-{Guid.NewGuid():N}"[..28] + "@example.test";

    /// <summary>
    /// Client signed in to the owner console. The token is shared by the whole run, so tests that change or lock
    /// the owner's account use their own (<see cref="CreatePlatformOwnerAsync"/>).
    /// </summary>
    public async Task<HttpClient> CreatePlatformClientAsync() => CreateClient(await _platformToken.Value);

    /// <summary>
    /// Brings the owner account back the way the API does when it starts, for tests that roll the schema of the
    /// shared database back and so lose it.
    /// </summary>
    public async Task RestorePlatformOwnerAsync()
    {
        await PlatformOwnerBootstrapper.EnsureAsync(Factory.Services, CancellationToken.None);
        _platformToken = NewPlatformToken();
    }

    private Lazy<Task<string>> NewPlatformToken() =>
        new(() => PlatformLoginAsync(SolvixApiFactory.PlatformOwnerEmail, SolvixApiFactory.PlatformOwnerPassword));

    public async Task<string> PlatformLoginAsync(string email, string password)
    {
        using var client = CreateClient();
        var login = await HttpAssert.OkAsync<PlatformLoginResponse>(
            await client.PostAsJsonAsync("/api/v1/platform/auth/login", new PlatformLoginRequest(email, password), Json));
        Assert.False(login.MfaRequired);
        return login.Session!.AccessToken;
    }

    /// <summary>A second platform owner, for tests that need to change the account. Only configuration can make one, so this arranges it in the database.</summary>
    public async Task<TenantSession> CreatePlatformOwnerAsync()
    {
        var account = await RegisterTenantAsync();
        Assert.Equal(1, await ExecuteAsOwnerAsync("UPDATE users SET is_platform_admin = true WHERE id = @id", ("id", account.OwnerUserId)));
        return account;
    }

    /// <summary>The platform owner adds a company; nobody has signed in to it yet.</summary>
    public async Task<CreateCompanyResponse> CreateCompanyAsync(string? name = null, SubscriptionTerms? terms = null)
    {
        var n = Interlocked.Increment(ref _counter);
        var slug = $"t{n}-{Guid.NewGuid():N}"[..20];
        using var platform = await CreatePlatformClientAsync();
        var response = await platform.PostAsJsonAsync(
            "/api/v1/platform/tenants",
            new CreateCompanyRequest(name ?? $"Tenant {n}", slug, $"owner-{slug}@example.test", "Owner " + n, terms ?? TrialTerms),
            Json);
        return await HttpAssert.OkAsync<CreateCompanyResponse>(response, HttpStatusCode.Created);
    }

    /// <summary>
    /// Adds a brand-new tenant the way it really happens: the platform owner creates the
    /// company, its administrator signs in with the temporary password and replaces it.
    /// Returns the administrator's session.
    /// </summary>
    public async Task<TenantSession> RegisterTenantAsync(string? name = null, string password = DefaultPassword)
    {
        var created = await CreateCompanyAsync(name);
        var auth = await LoginAsync(created.OwnerEmail, created.TemporaryPassword, created.Company.Slug);
        using var client = CreateClient(auth.AccessToken);
        var changed = await client.PostAsJsonAsync("/api/v1/auth/change-password", new ChangePasswordRequest(created.TemporaryPassword, password), Json);
        Assert.True(changed.StatusCode == HttpStatusCode.NoContent, $"Changing the temporary password failed: {changed.StatusCode} {await changed.Content.ReadAsStringAsync()}");
        return new TenantSession(created.Company.Id, created.Company.Slug, created.Company.Name, created.OwnerEmail, password, auth);
    }

    /// <summary>
    /// A tenant whose administrator still has to confirm the e-mail address (accounts made before
    /// companies were created by the platform owner can be in this state), with the confirmation e-mail sent.
    /// </summary>
    public async Task<TenantSession> RegisterUnverifiedTenantAsync()
    {
        var tenant = await RegisterTenantAsync();
        Assert.Equal(1, await ExecuteAsOwnerAsync("UPDATE users SET email_verified_at_utc = NULL WHERE id = @id", ("id", tenant.OwnerUserId)));
        using var client = CreateClient();
        var response = await client.PostAsJsonAsync("/api/v1/auth/resend-verification", new EmailRequest(tenant.OwnerEmail), Json);
        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        return tenant;
    }

    public async Task VerifyEmailAsync(string email)
    {
        var mail = await Emails.WaitForAsync(email, "Confirm your e-mail");
        using var client = CreateClient();
        var response = await client.PostAsJsonAsync("/api/v1/auth/verify-email", new VerifyEmailRequest(CapturingEmailSender.TokenFrom(mail)), Json);
        Assert.True(response.StatusCode == HttpStatusCode.NoContent, $"E-mail verification failed: {response.StatusCode} {await response.Content.ReadAsStringAsync()}");
    }

    /// <summary>Signs in an account without MFA and returns its session.</summary>
    public async Task<AuthResponse> LoginAsync(string email, string password, string? tenantSlug = null)
    {
        using var client = CreateClient();
        var response = await client.PostAsJsonAsync("/api/v1/auth/login", new LoginRequest(email, password, tenantSlug), Json);
        var login = await HttpAssert.OkAsync<LoginResponse>(response);
        Assert.False(login.MfaRequired, "Expected a password-only sign-in.");
        return login.Session!;
    }

    public async Task<HttpResponseMessage> TryLoginAsync(string email, string password, string? tenantSlug = null)
    {
        using var client = CreateClient();
        return await client.PostAsJsonAsync("/api/v1/auth/login", new LoginRequest(email, password, tenantSlug), Json);
    }

    /// <summary>The roles of the caller's tenant, by name.</summary>
    public static async Task<Dictionary<string, RoleDto>> RolesAsync(HttpClient client)
    {
        ArgumentNullException.ThrowIfNull(client);
        var roles = await HttpAssert.OkAsync<List<RoleDto>>(await client.GetAsync("/api/v1/roles"));
        return roles.ToDictionary(r => r.Name, StringComparer.Ordinal);
    }

    /// <summary>
    /// Adds a member the real way: an administrator invites, the invitee opens
    /// the e-mail, accepts (choosing a password when the account is new) and signs in.
    /// </summary>
    public async Task<MemberSession> AddMemberAsync(TenantSession tenant, string roleName, string? email = null, string password = DefaultPassword)
    {
        ArgumentNullException.ThrowIfNull(tenant);
        using var admin = CreateClient(tenant.Token);
        var roles = await RolesAsync(admin);
        return await AddMemberAsync(tenant, [roles[roleName].Id], email, password);
    }

    /// <summary>
    /// Adds a member holding exactly <paramref name="permissions"/> (through a custom role
    /// named after them, created on first use in the tenant).
    /// </summary>
    public async Task<MemberSession> AddMemberWithPermissionsAsync(TenantSession tenant, params string[] permissions)
    {
        ArgumentNullException.ThrowIfNull(tenant);
        ArgumentNullException.ThrowIfNull(permissions);
        using var admin = CreateClient(tenant.Token);
        var name = "Custom " + string.Join(" ", permissions.Order(StringComparer.Ordinal));
        var roles = await RolesAsync(admin);
        if (!roles.TryGetValue(name, out var role))
        {
            role = await HttpAssert.OkAsync<RoleDto>(
                await admin.PostAsJsonAsync("/api/v1/roles", new SaveRoleRequest(name, null, permissions), Json),
                HttpStatusCode.Created);
        }

        return await AddMemberAsync(tenant, [role.Id]);
    }

    public async Task<MemberSession> AddMemberAsync(TenantSession tenant, IReadOnlyList<Guid> roleIds, string? email = null, string password = DefaultPassword)
    {
        ArgumentNullException.ThrowIfNull(tenant);
        email ??= NewEmail("member");
        using var admin = CreateClient(tenant.Token);
        var already = Emails.Count(email, "invited");
        var invitation = await HttpAssert.OkAsync<InvitationDto>(
            await admin.PostAsJsonAsync("/api/v1/invitations", new CreateInvitationRequest(email, "Member " + email[..8], roleIds), Json),
            HttpStatusCode.Created);

        var accepted = await AcceptInvitationAsync(email, password, skip: already);
        var auth = await LoginAsync(email, password, tenant.Slug);
        return new MemberSession(auth.User.Id, email, password, invitation.Id, accepted.AccountCreated, auth);
    }

    public async Task<InvitationAcceptedDto> AcceptInvitationAsync(string email, string? password = DefaultPassword, int skip = 0)
    {
        var mail = await Emails.WaitForAsync(email, "invited", skip);
        using var client = CreateClient();
        return await HttpAssert.OkAsync<InvitationAcceptedDto>(await client.PostAsJsonAsync(
            "/api/v1/auth/invitations/accept",
            new AcceptInvitationRequest(CapturingEmailSender.TokenFrom(mail), "Invited Person", password),
            Json));
    }

    /// <summary>Runs SQL as the schema owner with Row-Level Security bypassed. For arranging time-dependent state only.</summary>
    public async Task<int> ExecuteAsOwnerAsync(string sql, params (string Name, object Value)[] parameters)
    {
        await using var connection = new NpgsqlConnection(Database.MigratorConnectionString);
        await connection.OpenAsync();
        await using (var bypass = new NpgsqlCommand("SELECT set_config('app.rls_bypass', 'on', false)", connection))
        {
            await bypass.ExecuteScalarAsync();
        }

        await using var command = new NpgsqlCommand(sql, connection);
        foreach (var (name, value) in parameters)
        {
            command.Parameters.AddWithValue(name, value);
        }

        return await command.ExecuteNonQueryAsync();
    }

    public async Task<T?> ScalarAsOwnerAsync<T>(string sql, params (string Name, object Value)[] parameters)
    {
        await using var connection = new NpgsqlConnection(Database.MigratorConnectionString);
        await connection.OpenAsync();
        await using (var bypass = new NpgsqlCommand("SELECT set_config('app.rls_bypass', 'on', false)", connection))
        {
            await bypass.ExecuteScalarAsync();
        }

        await using var command = new NpgsqlCommand(sql, connection);
        foreach (var (name, value) in parameters)
        {
            command.Parameters.AddWithValue(name, value);
        }

        var result = await command.ExecuteScalarAsync();
        return result is null or DBNull ? default : (T)result;
    }
}

public sealed record TenantSession(Guid TenantId, string Slug, string Name, string OwnerEmail, string OwnerPassword, AuthResponse Auth)
{
    public string Token => Auth.AccessToken;

    public Guid OwnerUserId => Auth.User.Id;
}

public sealed record MemberSession(Guid UserId, string Email, string Password, Guid InvitationId, bool AccountCreated, AuthResponse Auth)
{
    public string Token => Auth.AccessToken;
}

[CollectionDefinition(Name)]
public sealed class ApiCollection : ICollectionFixture<ApiFixture>
{
    public const string Name = "api";
}
