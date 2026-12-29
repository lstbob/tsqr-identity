using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using TSQR.Common.Results;
using TSQR.Identity.Domain.Entities;
using TSQR.Identity.Domain.Repositories;
using TSQR.Identity.Api.Dtos;
using TSQR.Identity.Application.IntegrationEvents;

namespace TSQR.Identity.IntegrationTests;

[Collection(IdentityCollection.Name)]
public sealed class UserNameChangedEndpointTests(IdentityDatabaseFixture fixture) : IntegrationTestBase(fixture)
{
    private readonly IdentityDatabaseFixture _fixture = fixture;

    private static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0x00, 0x00, 0x00, 0x0D];

    private WebApplicationFactory<Program> FactoryWithBump(Func<string, Task> afterRead) =>
        _fixture.Api.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("RabbitMq:Host", "broker.invalid");
            builder.UseSetting("RabbitMq:User", "dummy-user");
            builder.UseSetting("RabbitMq:Password", "dummy-password");
            builder.ConfigureTestServices(services =>
            {
                foreach (var hosted in services
                             .Where(d => d.ServiceType == typeof(IHostedService)
                                         && (d.ImplementationFactory is not null
                                             || d.ImplementationType?.Assembly.GetName().Name!.StartsWith("TSQR") == true))
                             .ToList())
                    services.Remove(hosted);

                var profiles = services.Last(d => d.ServiceType == typeof(IProfileRepository));
                services.Remove(profiles);
                services.AddScoped<IProfileRepository>(sp => new BumpingProfiles(
                    (IProfileRepository)ActivatorUtilities.CreateInstance(sp, profiles.ImplementationType!), afterRead));

                var admin = services.Last(d => d.ServiceType == typeof(IUserAdminRepository));
                services.Remove(admin);
                services.AddScoped<IUserAdminRepository>(sp => new BumpingAdminUsers(
                    (IUserAdminRepository)ActivatorUtilities.CreateInstance(sp, admin.ImplementationType!), afterRead));
            });
        });

    private Func<string, Task> BumpOnce()
    {
        var bumped = false;
        return async id =>
        {
            if (bumped)
                return;
            bumped = true;
            await Db.ExecuteAsync(
                "UPDATE user_profiles SET Bio = 'changed meanwhile' WHERE Id = @id", ("id", Guid.Parse(id)));
        };
    }

    [Fact]
    public async Task A_concurrent_change_during_put_profile_returns_409_and_writes_no_outbox_row()
    {
        var sub = await CreateProfileAsync("Grace", "Hopper");
        var rowsBefore = await OutboxCountAsync(sub);
        await using var factory = FactoryWithBump(BumpOnce());
        using var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", TestTokens.CreateWithoutPermissions(sub));

        var response = await client.PutAsJsonAsync("/api/profile", new UpdateProfileRequest("Margaret", "Hopper", null));

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal(rowsBefore, await OutboxCountAsync(sub));
        Assert.Equal(1, await NameVersionAsync(sub));
        Assert.Equal("Grace", await Db.ScalarAsync<string>("SELECT FirstName FROM user_profiles WHERE Id = @id", ("id", sub)));
    }

    [Fact]
    public async Task A_concurrent_change_during_put_user_returns_409_and_writes_no_outbox_row()
    {
        var userId = await CreateProfileAsync("Grace", "Hopper");
        var rowsBefore = await OutboxCountAsync(userId);
        await using var factory = FactoryWithBump(BumpOnce());
        using var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", AdminToken(Guid.NewGuid()));

        var response = await client.PutAsJsonAsync($"/api/users/{userId}", new UpdateUserRequest("Margaret", "Hamilton"));

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal(rowsBefore, await OutboxCountAsync(userId));
        Assert.Equal(1, await NameVersionAsync(userId));
        Assert.Equal("Grace", await Db.ScalarAsync<string>("SELECT FirstName FROM user_profiles WHERE Id = @id", ("id", userId)));
    }

    [Fact]
    public async Task A_stale_profile_save_returns_a_conflict_from_the_xmin_guard_and_writes_no_outbox_row()
    {
        var userId = await CreateProfileAsync("Grace", "Hopper");
        var rowsBefore = await OutboxCountAsync(userId);
        using var scope = _fixture.Api.Services.CreateScope();
        var profiles = scope.ServiceProvider.GetRequiredService<IProfileRepository>();
        var stale = (await profiles.GetByIdAsync(userId.ToString()))!;
        await Db.ExecuteAsync("UPDATE user_profiles SET Bio = 'x' WHERE Id = @id", ("id", userId));
        Assert.True(stale.UpdateProfile("Margaret", null, null, "actor").IsSuccess);

        var result = await profiles.SaveProfileAsync(stale);

        Assert.True(result.IsFailure);
        Assert.IsType<TSQR.Common.Errors.ConflictError>(result.Error);
        Assert.Equal(rowsBefore, await OutboxCountAsync(userId));
        Assert.Equal("Grace", await Db.ScalarAsync<string>("SELECT FirstName FROM user_profiles WHERE Id = @id", ("id", userId)));
        Assert.Equal(1, await NameVersionAsync(userId));
    }

    [Fact]
    public async Task A_stale_admin_save_returns_a_conflict_from_the_xmin_guard_and_writes_no_outbox_row()
    {
        var userId = await CreateProfileAsync("Grace", "Hopper");
        var rowsBefore = await OutboxCountAsync(userId);
        using var scope = _fixture.Api.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<IUserAdminRepository>();
        var stale = (await users.GetByIdAsync(userId.ToString()))!;
        await Db.ExecuteAsync("UPDATE user_profiles SET Bio = 'x' WHERE Id = @id", ("id", userId));
        Assert.True(stale.UpdateProfile("Margaret", null, null, "actor").IsSuccess);

        var result = await users.SaveNameAsync(stale);

        Assert.True(result.IsFailure);
        Assert.IsType<TSQR.Common.Errors.ConflictError>(result.Error);
        Assert.Equal(rowsBefore, await OutboxCountAsync(userId));
        Assert.Equal("Grace", await Db.ScalarAsync<string>("SELECT FirstName FROM user_profiles WHERE Id = @id", ("id", userId)));
        Assert.Equal(1, await NameVersionAsync(userId));
    }

    private Task<long> OutboxCountAsync(Guid userId) =>
        Db.ScalarAsync<long>(
            "SELECT COUNT(*) FROM OutboxMessages WHERE EventType LIKE '%UserNameChanged%' AND Payload LIKE @p",
            ("p", $"%{userId}%"));

    private async Task<int> NameVersionAsync(Guid userId) =>
        await Db.ScalarAsync<int>("SELECT NameVersion FROM user_profiles WHERE Id = @id", ("id", userId));

    private HttpClient UserClient(Guid sub) => ClientFor(TestTokens.CreateWithoutPermissions(sub));

    [Fact]
    public async Task Put_profile_writes_the_name_version_and_one_outbox_row()
    {
        var sub = Guid.NewGuid();
        using var client = UserClient(sub);

        var put = await client.PutAsJsonAsync("/api/profile", new UpdateProfileRequest("Grace", "Hopper", null));

        Assert.Equal(HttpStatusCode.OK, put.StatusCode);
        Assert.Equal(1, await NameVersionAsync(sub));
        Assert.Equal(1, await OutboxCountAsync(sub));
        var payload = await Db.ScalarAsync<string>(
            "SELECT Payload FROM OutboxMessages WHERE EventType LIKE '%UserNameChanged%' AND Payload LIKE @p",
            ("p", $"%{sub}%"));
        var published = JsonSerializer.Deserialize<UserNameChanged>(
            payload!, new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
        Assert.Equal(sub, published.UserId);
        Assert.Equal("Grace Hopper", published.FullName);
        Assert.Equal(1, published.NameVersion);
    }

    [Fact]
    public async Task A_repeat_with_the_same_names_adds_no_outbox_row()
    {
        var sub = Guid.NewGuid();
        using var client = UserClient(sub);
        await client.PutAsJsonAsync("/api/profile", new UpdateProfileRequest("Grace", "Hopper", null));

        var again = await client.PutAsJsonAsync("/api/profile", new UpdateProfileRequest("Grace", "Hopper", "Admiral"));
        Assert.Equal(HttpStatusCode.OK, again.StatusCode);
        Assert.Equal(1, await NameVersionAsync(sub));
        Assert.Equal(1, await OutboxCountAsync(sub));

        var renamed = await client.PutAsJsonAsync("/api/profile", new UpdateProfileRequest("Grace", "Murray", null));
        Assert.Equal(HttpStatusCode.OK, renamed.StatusCode);
        Assert.Equal(2, await NameVersionAsync(sub));
        Assert.Equal(2, await OutboxCountAsync(sub));
    }

    [Fact]
    public async Task Put_user_writes_the_name_version_and_one_outbox_row()
    {
        var userId = await CreateProfileAsync("Grace", "Hopper");
        var versionBefore = await NameVersionAsync(userId);
        var rowsBefore = await OutboxCountAsync(userId);
        using var admin = ClientFor(AdminToken(Guid.NewGuid()));

        var response = await admin.PutAsJsonAsync($"/api/users/{userId}", new UpdateUserRequest("Margaret", "Hamilton"));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(versionBefore + 1, await NameVersionAsync(userId));
        Assert.Equal(rowsBefore + 1, await OutboxCountAsync(userId));

        var same = await admin.PutAsJsonAsync($"/api/users/{userId}", new UpdateUserRequest("Margaret", "Hamilton"));
        Assert.Equal(HttpStatusCode.OK, same.StatusCode);
        Assert.Equal(versionBefore + 1, await NameVersionAsync(userId));
        Assert.Equal(rowsBefore + 1, await OutboxCountAsync(userId));
    }

    [Fact]
    public async Task Suspend_reinstate_and_avatar_upload_keep_the_name_version()
    {
        var userId = await CreateProfileAsync("Grace", "Hopper");
        var version = await NameVersionAsync(userId);
        Assert.Equal(1, version);
        using var admin = ClientFor(AdminToken(Guid.NewGuid()));

        var suspend = await admin.PostAsJsonAsync(
            $"/api/users/{userId}/suspend",
            new SuspendUserRequest(DateTime.UtcNow.AddDays(7), "Name version check"));
        Assert.Equal(HttpStatusCode.OK, suspend.StatusCode);
        Assert.Equal(version, await NameVersionAsync(userId));

        var reinstate = await admin.PostAsync($"/api/users/{userId}/reinstate", content: null);
        Assert.Equal(HttpStatusCode.OK, reinstate.StatusCode);
        Assert.Equal(version, await NameVersionAsync(userId));

        using var client = UserClient(userId);
        var part = new ByteArrayContent(Png);
        part.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
        var upload = await client.PostAsync(
            "/api/profile/avatar", new MultipartFormDataContent { { part, "file", "avatar.png" } });
        Assert.Equal(HttpStatusCode.OK, upload.StatusCode);
        Assert.Equal(version, await NameVersionAsync(userId));
        Assert.Equal(1, await OutboxCountAsync(userId));
    }

    private sealed class BumpingProfiles(IProfileRepository inner, Func<string, Task> afterRead)
        : IProfileRepository
    {
        public async Task<UserProfile?> GetByIdAsync(string userId, CancellationToken ct = default)
        {
            var profile = await inner.GetByIdAsync(userId, ct);
            if (profile is not null)
                await afterRead(userId);
            return profile;
        }

        public Task<bool> ExistsAsync(string userId, CancellationToken ct = default) => inner.ExistsAsync(userId, ct);
        public Task<bool> IsDeletedAsync(string userId, CancellationToken ct = default) => inner.IsDeletedAsync(userId, ct);
        public Task<string?> FindEmailHolderAsync(string email, string exceptUserId, CancellationToken ct = default) =>
            inner.FindEmailHolderAsync(email, exceptUserId, ct);
        public Task<bool> CreateAsync(UserProfile profile, CancellationToken ct = default) => inner.CreateAsync(profile, ct);
        public Task<bool> ConfirmAccountAsync(UserProfile profile, CancellationToken ct = default) =>
            inner.ConfirmAccountAsync(profile, ct);
        public Task<Result> SaveEmailAsync(UserProfile profile, CancellationToken ct = default) => inner.SaveEmailAsync(profile, ct);
        public Task<Result> SaveProfileAsync(UserProfile profile, CancellationToken ct = default) => inner.SaveProfileAsync(profile, ct);
        public Task<bool> TryRegisterAsync(UserProfile profile, CancellationToken ct = default) => inner.TryRegisterAsync(profile, ct);
        public Task<IReadOnlyList<string>> GetExpiredRegistrationIdsAsync(DateTime cutoff, int limit, CancellationToken ct = default) =>
            inner.GetExpiredRegistrationIdsAsync(cutoff, limit, ct);
        public Task<bool> DeleteExpiredRegistrationAsync(UserProfile profile, CancellationToken ct = default) =>
            inner.DeleteExpiredRegistrationAsync(profile, ct);
        public Task UpsertAsync(UserProfile profile, CancellationToken ct = default) => inner.UpsertAsync(profile, ct);
        public Task UpdateAsync(UserProfile profile, CancellationToken ct = default) => inner.UpdateAsync(profile, ct);
    }

    private sealed class BumpingAdminUsers(IUserAdminRepository inner, Func<string, Task> afterRead)
        : IUserAdminRepository
    {
        public async Task<UserProfile?> GetByIdAsync(string userId, CancellationToken ct = default)
        {
            var user = await inner.GetByIdAsync(userId, ct);
            if (user is not null)
                await afterRead(userId);
            return user;
        }

        public Task<List<UserProfile>> GetAllAsync(CancellationToken ct = default) => inner.GetAllAsync(ct);
        public Task<Result> SaveNameAsync(UserProfile user, CancellationToken ct = default) => inner.SaveNameAsync(user, ct);
        public Task UpdateAsync(UserProfile user, CancellationToken ct = default) => inner.UpdateAsync(user, ct);
        public Task DeleteAsync(string userId, string? deletedBy = null, CancellationToken ct = default) =>
            inner.DeleteAsync(userId, deletedBy, ct);
    }
}
