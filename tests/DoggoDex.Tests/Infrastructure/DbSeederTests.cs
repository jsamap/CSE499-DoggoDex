using DoggoDex.Api.Infrastructure;
using DoggoDex.Api.Models;
using DoggoDex.Shared.Models;
using DoggoDex.Tests.Integration;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace DoggoDex.Tests.Infrastructure;

/// <summary>
/// The seeder's own half of the rule: <see cref="DbSeeder.SeedAsync"/> must never create the Admin account or
/// an account with the published <see cref="DbSeeder.SeedPassword"/> unless it is told this is Development.
/// Each test gets a database of its own — created, migrated and dropped — so the shared test database and its
/// "already has users" guard cannot interfere. No-ops without <c>ConnectionStrings__DefaultConnection</c>,
/// like the other integration tests.
/// </summary>
public class DbSeederTests : IAsyncLifetime
{
    private string? _maintenanceConnectionString;
    private string? _databaseName;
    private AppDbContext? _context;

    public async Task InitializeAsync()
    {
        if (!ApiFactory.HasDatabase)
        {
            return;
        }

        var builder = new NpgsqlConnectionStringBuilder(
            Environment.GetEnvironmentVariable(ApiFactory.ConnectionStringVariable));

        _maintenanceConnectionString = builder.ConnectionString;
        _databaseName = $"seedtest_{Guid.NewGuid():N}";

        await ExecuteAsync(_maintenanceConnectionString, $"CREATE DATABASE \"{_databaseName}\"");

        builder.Database = _databaseName;
        _context = CreateContext(builder.ConnectionString);

        await _context.Database.MigrateAsync();
    }

    public async Task DisposeAsync()
    {
        if (_context is not null)
        {
            await _context.DisposeAsync();
        }

        if (_maintenanceConnectionString is not null && _databaseName is not null)
        {
            await ExecuteAsync(
                _maintenanceConnectionString,
                $"DROP DATABASE IF EXISTS \"{_databaseName}\" WITH (FORCE)");
        }
    }

    [Fact]
    public async Task SeedAsync_OutsideDevelopment_CreatesNoAdminAndNoUsablePassword()
    {
        if (!ApiFactory.HasDatabase)
        {
            return;
        }

        await DbSeeder.SeedAsync(_context!, allowDemoAccounts: false);

        var users = await _context!.Users.ToListAsync();

        Assert.Equal(5, users.Count);
        Assert.DoesNotContain(users, u => u.Email == DbSeeder.AdminEmail);
        Assert.DoesNotContain(users, u => u.Role == UserRole.Admin);

        // The published password must not open a single account seeded outside Development.
        var hasher = new PasswordHasher<User>();
        Assert.All(users, user => Assert.Equal(
            PasswordVerificationResult.Failed,
            hasher.VerifyHashedPassword(user, user.PasswordHash, DbSeeder.SeedPassword)));
    }

    [Fact]
    public async Task SeedAsync_InDevelopment_CreatesTheDemoSetAndTheAdminAccount()
    {
        if (!ApiFactory.HasDatabase)
        {
            return;
        }

        await DbSeeder.SeedAsync(_context!, allowDemoAccounts: true);

        var admin = await _context!.Users.SingleAsync(u => u.Email == DbSeeder.AdminEmail);

        Assert.Equal(UserRole.Admin, admin.Role);
        Assert.NotEqual(
            PasswordVerificationResult.Failed,
            new PasswordHasher<User>().VerifyHashedPassword(admin, admin.PasswordHash, DbSeeder.SeedPassword));

        Assert.Equal(6, await _context.Users.CountAsync());
        Assert.Equal(2, await _context.Owners.CountAsync());
        Assert.Equal(3, await _context.Dogs.CountAsync());
        Assert.Equal(2, await _context.Establishments.CountAsync());
        Assert.Equal(7, await _context.Reviews.CountAsync());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SeedAsync_RunTwice_AddsNothing(bool allowDemoAccounts)
    {
        if (!ApiFactory.HasDatabase)
        {
            return;
        }

        await DbSeeder.SeedAsync(_context!, allowDemoAccounts);

        var users = await _context!.Users.CountAsync();
        var reviews = await _context.Reviews.CountAsync();

        await DbSeeder.SeedAsync(_context, allowDemoAccounts);

        Assert.Equal(users, await _context.Users.CountAsync());
        Assert.Equal(reviews, await _context.Reviews.CountAsync());
    }

    private static AppDbContext CreateContext(string connectionString) =>
        new(new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql(connectionString)
            .AddInterceptors(new SlugSaveChangesInterceptor())
            .Options);

    /// <summary>Runs one administrative statement (CREATE/DROP DATABASE) outside any transaction.</summary>
    private static async Task ExecuteAsync(string connectionString, string sql)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);

        await command.ExecuteNonQueryAsync();
    }
}

