namespace Solvix.IntegrationTests.Fixtures;

using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Solvix.Modules.Identity.Application.Auth;
using Solvix.Modules.Identity.Application.Platform;
using Solvix.Modules.Tenancy.Application.Platform;

/// <summary>Shared, sequentially-used API + database for the whole integration run.</summary>
public sealed class ApiFixture : IAsyncLifetime
{
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
    };

    private PostgresTestDatabase? _database;
    private int _counter;

    public SolvixApiFactory Factory { get; private set; } = null!;

    public PostgresTestDatabase Database => _database!;

    public string RedisConnection { get; } = Environment.GetEnvironmentVariable("SOLVIX_TEST_REDIS") ?? "localhost:6379";

    public async Task InitializeAsync()
    {
        _database = await PostgresTestDatabase.CreateAsync();
        Factory = new SolvixApiFactory(_database, RedisConnection, $"solvix-test-{Guid.NewGuid():N}:");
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

    public HttpClient CreateClient(string? accessToken = null)
    {
        var client = Factory.CreateClient();
        if (accessToken is not null)
        {
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        }

        return client;
    }

    /// <summary>Signs in as the platform owner and returns an API client carrying that token.</summary>
    public async Task<HttpClient> CreatePlatformClientAsync()
    {
        // Idempotent. Needed because MigrationTests rolls the schema back and forward, which wipes the owner row.
        await PlatformAdminBootstrapper.EnsureAsync(Factory.Services);
        using var anonymous = CreateClient();
        var response = await anonymous.PostAsJsonAsync(
            "/api/v1/platform/auth/login",
            new LoginRequest(SolvixApiFactory.PlatformOwnerEmail, SolvixApiFactory.PlatformOwnerPassword, null),
            Json);
        var login = await HttpAssert.OkAsync<PlatformAuthResponse>(response);
        return CreateClient(login.AccessToken);
    }

    /// <summary>
    /// Onboards a brand-new company the way production does (the platform owner creates it) and
    /// returns its owner's session after the owner replaced the temporary password with <paramref name="password"/>.
    /// Defaults to an unlimited Enterprise plan so unrelated tests never hit a plan limit.
    /// </summary>
    public async Task<TenantSession> RegisterTenantAsync(
        string? name = null,
        string password = "Passw0rd!Secure",
        string plan = "enterprise",
        int? maxDevices = null,
        int? maxUsers = null)
    {
        var n = Interlocked.Increment(ref _counter);
        var slug = $"t{n}-{Guid.NewGuid():N}"[..20];
        name ??= $"Tenant {n}";
        var email = $"owner-{slug}@example.test";

        using var platform = await CreatePlatformClientAsync();
        var created = await HttpAssert.OkAsync<CreateCompanyResponse>(
            await platform.PostAsJsonAsync(
                "/api/v1/platform/tenants",
                new CreateCompanyRequest(name, slug, email, "Owner " + n, plan, null, maxDevices, maxUsers, null),
                Json),
            System.Net.HttpStatusCode.Created);

        // First sign-in with the temporary password, then the owner chooses their own.
        var temporary = await LoginAsync(email, created.TemporaryPassword);
        Assert.True(temporary.MustChangePassword);
        using (var owner = CreateClient(temporary.AccessToken))
        {
            var change = await owner.PostAsJsonAsync(
                "/api/v1/auth/change-password",
                new ChangePasswordRequest(created.TemporaryPassword, password),
                Json);
            Assert.True(change.IsSuccessStatusCode, await change.Content.ReadAsStringAsync());
        }

        var auth = await LoginAsync(email, password);
        Assert.False(auth.MustChangePassword);
        return new TenantSession(created.Company.Id, created.Company.Slug, created.Company.Name, email, password, auth);
    }

    public async Task<AuthResponse> LoginAsync(string email, string password, string? tenantSlug = null)
    {
        using var client = CreateClient();
        var response = await client.PostAsJsonAsync("/api/v1/auth/login", new LoginRequest(email, password, tenantSlug), Json);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<AuthResponse>(Json))!;
    }
}

public sealed record TenantSession(Guid TenantId, string Slug, string Name, string OwnerEmail, string OwnerPassword, AuthResponse Auth)
{
    public string Token => Auth.AccessToken;
}

[CollectionDefinition(Name)]
public sealed class ApiCollection : ICollectionFixture<ApiFixture>
{
    public const string Name = "api";
}
