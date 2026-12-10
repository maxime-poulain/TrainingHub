using AwesomeAssertions;
using Microsoft.AspNetCore.Identity;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using TrainingHub.Shared.Infrastructure.ThirdParty.Identity;
using TrainingHub.TrainingCatalog.Infrastructure.Queries;
using Xunit;

namespace TrainingHub.TrainingCatalog.Infrastructure.Tests.Queries;

/// <summary>
/// Behavior covered for the read of an account's language by the account itself (ADR 0091): what
/// the store wrote is what the port answers, and an absence is passed through as one.
/// </summary>
/// <remarks>
/// Against SQLite through the real Identity model, like the store's own suite: the preference is
/// a row of the Identity store, and it is written here through <see cref="AccountLanguageStore"/>
/// so that the port is read against what a host would have left there.
/// <para>
/// The port is declared with the shared application contracts and answered here, because its
/// other half starts from a trainer and so takes this module's context (ADR 0108). That half is
/// covered where the trainer's contact details are read, against the write model it projects from.
/// </para>
/// </remarks>
public sealed class AccountLanguageQueryTests : IAsyncLifetime
{
    private readonly SqliteConnection _connection = new("DataSource=:memory:");
    private TrainingIdentityDbContext _context = null!;
    private AccountLanguageStore _store = null!;
    private Guid _knownUserId;

    /// <summary>Opens the database, builds the Identity schema on it, and seeds one account.</summary>
    public async Task InitializeAsync()
    {
        await _connection.OpenAsync();

        _context = new TrainingIdentityDbContext(new DbContextOptionsBuilder<TrainingIdentityDbContext>()
            .UseSqlite(_connection)
            .Options);

        await _context.Database.EnsureCreatedAsync();

        var account = new IdentityUser<Guid>
        {
            Id = Guid.CreateVersion7(),
            UserName = "grace.hopper",
            NormalizedUserName = "GRACE.HOPPER",
            Email = "grace.hopper@example.org",
            NormalizedEmail = "GRACE.HOPPER@EXAMPLE.ORG",
            SecurityStamp = Guid.NewGuid().ToString(),
        };

        _context.Users.Add(account);
        await _context.SaveChangesAsync();

        _knownUserId = account.Id;
        _store = new AccountLanguageStore(_context);
    }

    /// <summary>Closes the context and, with the connection, the database.</summary>
    public async Task DisposeAsync()
    {
        await _context.DisposeAsync();
        await _connection.DisposeAsync();
    }

    /// <summary>
    /// By user id async, an account that stated no preference, answers nothing.
    /// </summary>
    /// <remarks>
    /// Null rather than the default, because the fallback belongs to the composer: this is the
    /// silence ADR 0091 passes through rather than fills, and every account created before this
    /// table sends it.
    /// </remarks>
    [Fact]
    public async Task ByUserIdAsync_AnAccountThatStatedNoPreference_AnswersNothing()
    {
        var language = await Query().ByUserIdAsync(_knownUserId);

        language.Should().BeNull();
    }

    /// <summary>
    /// By user id async, an account that chose, answers what it chose.
    /// </summary>
    [Fact]
    public async Task ByUserIdAsync_AnAccountThatChose_AnswersWhatItChose()
    {
        await _store.SetAsync(_knownUserId, "ru");

        var language = await Query().ByUserIdAsync(_knownUserId);

        language.Should().Be("ru");
    }

    /// <summary>The read port over the same database, for the questions the store's writes answer.</summary>
    /// <remarks>
    /// The business context is null because <c>ByUserIdAsync</c> never opens it — the preference
    /// is a row of the Identity store alone.
    /// </remarks>
    private AccountLanguageQuery Query() => new(null!, _context);
}
