using AwesomeAssertions;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using TrainingHub.Shared.Common.Errors;
using TrainingHub.Shared.Application.Outbox;
using TrainingHub.Shared.Common.Pagination;
using TrainingHub.Shared.Infrastructure.Outbox;
using TrainingHub.Shared.Infrastructure.ThirdParty.EfCore.Outbox;
using Xunit;

namespace TrainingHub.Shared.Infrastructure.Tests.Outbox;

/// <summary>
/// What an operator can see and do about the messages delivery gave up on (ADR 0061).
/// </summary>
/// <remarks>
/// Against SQLite through the outbox's real mapping, for the reason <c>TitleUniquenessTests</c> gives: the
/// selection is a predicate a database has to answer, and the in-memory provider would answer it in
/// LINQ to objects — the one evaluation this suite exists not to trust.
/// <para>
/// It does not exercise <c>OutboxProcessor</c>, and cannot: the worker's claim is an
/// <c>UPDATE … OUTPUT</c> with <c>READPAST</c>, which is SQL Server and nothing else. What the
/// requeue owes the processor — that the delivery ledger survives it — is asserted here on the rows,
/// and end to end by the Docker-bound suites.
/// </para>
/// </remarks>
public sealed class OutboxOperationsTests : IAsyncLifetime
{
    private const int MaxAttempts = 5;

    private static readonly DateTime Recorded = new(2026, 8, 9, 12, 0, 0, DateTimeKind.Utc);

    /// <summary>A clock stopped at a value the assertions can name.</summary>
    private sealed class StoppedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private static readonly DateTimeOffset Requeued = new(2026, 8, 9, 18, 0, 0, TimeSpan.Zero);

    private readonly SqliteConnection _connection = new("DataSource=:memory:");
    private readonly SqliteConnection _otherConnection = new("DataSource=:memory:");
    private readonly TimeProvider _clock = new StoppedClock(Requeued);
    private OutboxOnlyContext _context = null!;
    private OutboxOnlyContext _otherContext = null!;
    private IOutboxOperations _operations = null!;
    private IOutboxOperations _bothOutboxes = null!;

    /// <summary>
    /// Opens the connections two outboxes live inside, as two bounded contexts' would, and builds
    /// the schema on each.
    /// </summary>
    public async Task InitializeAsync()
    {
        _context = await OpenAsync(_connection);
        _otherContext = await OpenAsync(_otherConnection);

        _operations = OperationsOver(_context);
        _bothOutboxes = OperationsOver(_context, _otherContext);
    }

    /// <summary>Closes the contexts and, with the connections, the databases themselves.</summary>
    public async Task DisposeAsync()
    {
        await _context.DisposeAsync();
        await _otherContext.DisposeAsync();
        await _connection.DisposeAsync();
        await _otherConnection.DisposeAsync();
    }

    private static async Task<OutboxOnlyContext> OpenAsync(SqliteConnection connection)
    {
        await connection.OpenAsync();

        var context = new OutboxOnlyContext(new DbContextOptionsBuilder<OutboxOnlyContext>()
            .UseSqlite(connection)
            .Options);

        await context.Database.EnsureCreatedAsync();

        return context;
    }

    private OutboxOperations OperationsOver(params OutboxOnlyContext[] contexts) =>
        new(
            [.. contexts.Select(context => new OutboxSession(context))],
            _clock,
            Options.Create(new OutboxOptions { MaxAttempts = MaxAttempts }),
            NullLogger<OutboxOperations>.Instance);

    /// <summary>
    /// Get poisoned async, answers the spent budgets, and nothing else.
    /// </summary>
    /// <remarks>
    /// The predicate is the claim query's exclusion read the other way round, so this fact is what
    /// keeps the two definitions of "poison" the same one.
    /// </remarks>
    [Fact]
    public async Task GetPoisonedAsync_AnswersTheSpentBudgets_AndNothingElse()
    {
        var poisoned = await GivenMessageAsync("TrainerCreated", Recorded, attempts: MaxAttempts);
        await GivenMessageAsync("TrainingCreated", Recorded, attempts: MaxAttempts - 1);
        await GivenMessageAsync("TrainingEdited", Recorded, attempts: 0);
        await GivenMessageAsync("TrainingDeleted", Recorded, attempts: MaxAttempts, delivered: true);

        var page = await _operations.GetPoisonedAsync(new PageRequest());

        page.TotalCount.Should().Be(1, "a message is poison only once its budget is spent and it is still owed");
        page.Items.Should().ContainSingle().Which.Id.Should().Be(poisoned.Id);
    }

    /// <summary>
    /// Get poisoned async, answers in the order the worker would have delivered them.
    /// </summary>
    [Fact]
    public async Task GetPoisonedAsync_AnswersInTheOrderTheWorkerWouldHaveDeliveredThem()
    {
        var newest = await GivenMessageAsync("TrainerCreated", Recorded.AddMinutes(2), attempts: MaxAttempts);
        var oldest = await GivenMessageAsync("TrainingCreated", Recorded, attempts: MaxAttempts);
        var middle = await GivenMessageAsync("TrainingEdited", Recorded.AddMinutes(1), attempts: MaxAttempts);

        var page = await _operations.GetPoisonedAsync(new PageRequest());

        page.Items.Select(message => message.Id).Should().Equal(
            [oldest.Id, middle.Id, newest.Id],
            "a backlog is read oldest first, which is the order it would have been delivered in");
    }

    /// <summary>
    /// Get poisoned async, counts everything poisoned, and answers one page of it.
    /// </summary>
    [Fact]
    public async Task GetPoisonedAsync_CountsEverythingPoisoned_AndAnswersOnePageOfIt()
    {
        for (var minute = 0; minute < 3; minute++)
        {
            await GivenMessageAsync("TrainerCreated", Recorded.AddMinutes(minute), attempts: MaxAttempts);
        }

        var page = await _operations.GetPoisonedAsync(new PageRequest { Page = 2, PageSize = 2 });

        page.TotalCount.Should().Be(3, "the count describes the whole backlog, not the slice read");
        page.Items.Should().ContainSingle();
    }

    /// <summary>
    /// Get poisoned async, names the consumers a retry would skip.
    /// </summary>
    /// <remarks>
    /// The column that turns "press retry and hope" into a decision: the ledger's rows say what a
    /// requeue will <em>not</em> run again (ADR 0034).
    /// </remarks>
    [Fact]
    public async Task GetPoisonedAsync_NamesTheConsumersARetryWouldSkip()
    {
        var message = await GivenMessageAsync("TrainerCreated", Recorded, attempts: MaxAttempts);
        var untouched = await GivenMessageAsync("TrainingCreated", Recorded.AddMinutes(1), attempts: MaxAttempts);
        await GivenDeliveryAsync(message, "WelcomeEmail");
        await GivenDeliveryAsync(message, "SearchIndex");

        var page = await _operations.GetPoisonedAsync(new PageRequest());

        page.Items.Single(entry => entry.Id == message.Id).DeliveredConsumers
            .Should().Equal(["SearchIndex", "WelcomeEmail"]);
        page.Items.Single(entry => entry.Id == untouched.Id).DeliveredConsumers
            .Should().BeEmpty("no consumer settled, so a retry runs all of them");
    }

    /// <summary>
    /// Requeue async, gives back the budget, and leaves the ledger alone.
    /// </summary>
    /// <remarks>
    /// The two halves of the operation, asserted together because separating them would let one
    /// pass while the other made it dangerous.
    /// </remarks>
    [Fact]
    public async Task RequeueAsync_GivesBackTheBudget_AndLeavesTheLedgerAlone()
    {
        var message = await GivenMessageAsync("TrainerCreated", Recorded, attempts: MaxAttempts);
        await GivenDeliveryAsync(message, "WelcomeEmail");

        var result = await _operations.RequeueAsync(message.Id);

        result.Match(() => true, _ => false).Should().BeTrue();

        var reloaded = await _context.Set<OutboxMessage>().SingleAsync(candidate => candidate.Id == message.Id);
        reloaded.Attempts.Should().Be(0);
        reloaded.NextAttemptOnUtc.Should().BeNull("an operator asking for a retry means now");
        reloaded.RequeuedOnUtc.Should().Be(_clock.GetUtcNow().UtcDateTime);
        reloaded.MayHaveSettledConsumers.Should().BeTrue(
            "the counter no longer answers that question, and the processor asks this one");

        var ledger = await _context.Set<OutboxMessageConsumer>()
            .Where(delivery => delivery.MessageId == message.Id)
            .ToListAsync();

        ledger.Should().ContainSingle().Which.ConsumerName.Should().Be(
            "WelcomeEmail", "a retry that replayed a settled consumer would send a second welcome email");
    }

    /// <summary>
    /// Requeue async, a message nobody stored, is refused as not found.
    /// </summary>
    [Fact]
    public async Task RequeueAsync_AMessageNobodyStored_IsRefusedAsNotFound()
    {
        var result = await _operations.RequeueAsync(Guid.CreateVersion7());

        ErrorCodesOf(result).Should().Equal([ErrorCodes.NotFound]);
    }

    /// <summary>
    /// Requeue async, a message still inside its budget, is refused as not poison.
    /// </summary>
    /// <remarks>
    /// It is already scheduled. Accepting this would move its next attempt forward, which is a
    /// decision nobody asked for and one no button on the screen offers.
    /// </remarks>
    [Fact]
    public async Task RequeueAsync_AMessageStillInsideItsBudget_IsRefusedAsNotPoison()
    {
        var message = await GivenMessageAsync("TrainerCreated", Recorded, attempts: MaxAttempts - 1);

        var result = await _operations.RequeueAsync(message.Id);

        ErrorCodesOf(result).Should().Equal([OutboxErrorCodes.NotPoison]);
    }

    /// <summary>
    /// Requeue async, a message already delivered, is refused as not poison.
    /// </summary>
    [Fact]
    public async Task RequeueAsync_AMessageAlreadyDelivered_IsRefusedAsNotPoison()
    {
        var message = await GivenMessageAsync(
            "TrainerCreated", Recorded, attempts: MaxAttempts, delivered: true);

        var result = await _operations.RequeueAsync(message.Id);

        ErrorCodesOf(result).Should().Equal([OutboxErrorCodes.NotPoison]);
    }

    /// <summary>
    /// Get poisoned async, over two outboxes, answers one list in the order the worker would have
    /// delivered them.
    /// </summary>
    /// <remarks>
    /// Each bounded context stages its facts in an outbox of its own, and the operator still reads
    /// one backlog (ADR 0132): interleaved by the moment each fact occurred, as one table would
    /// order them.
    /// </remarks>
    [Fact]
    public async Task GetPoisonedAsync_OverTwoOutboxes_AnswersOneListInDeliveryOrder()
    {
        var oldest = await GivenMessageAsync("TrainerCreated", Recorded, attempts: MaxAttempts);
        var middle = await GivenMessageAsync("TrainingSessionCanceled", Recorded.AddMinutes(1), attempts: MaxAttempts, _otherContext);
        var newest = await GivenMessageAsync("TrainingEdited", Recorded.AddMinutes(2), attempts: MaxAttempts);
        await GivenMessageAsync("TrainingOccurrenceRescheduled", Recorded, attempts: 0, _otherContext);

        var page = await _bothOutboxes.GetPoisonedAsync(new PageRequest());

        page.TotalCount.Should().Be(3, "the count adds up the poison of every outbox, and only the poison");
        page.Items.Select(message => message.Id).Should().Equal(
            [oldest.Id, middle.Id, newest.Id],
            "the backlog of a host is one list, whichever outbox a fact was staged in");
    }

    /// <summary>
    /// Get poisoned async, over two outboxes, cuts a later page from their merge, ledger included.
    /// </summary>
    [Fact]
    public async Task GetPoisonedAsync_OverTwoOutboxes_CutsALaterPageFromTheirMerge()
    {
        await GivenMessageAsync("TrainerCreated", Recorded, attempts: MaxAttempts, _otherContext);
        await GivenMessageAsync("TrainingCreated", Recorded.AddMinutes(1), attempts: MaxAttempts);
        var third = await GivenMessageAsync("TrainingSessionCanceled", Recorded.AddMinutes(2), attempts: MaxAttempts, _otherContext);
        await GivenMessageAsync("TrainingEdited", Recorded.AddMinutes(3), attempts: MaxAttempts);
        await GivenDeliveryAsync(third, "NotifyParticipants", _otherContext);

        var page = await _bothOutboxes.GetPoisonedAsync(new PageRequest { Page = 2, PageSize = 2 });

        page.TotalCount.Should().Be(4);
        page.Items.Should().HaveCount(2);
        page.Items[0].Id.Should().Be(third.Id, "the second page starts where the merged order says, not where one table's does");
        page.Items[0].DeliveredConsumers.Should().Equal(
            ["NotifyParticipants"],
            "the ledger asked is the one of the outbox the message sits in");
    }

    /// <summary>
    /// Get poisoned async, over two outboxes, answers an empty page past the last, however large
    /// its number.
    /// </summary>
    /// <remarks>
    /// Six messages, because the first number wraps to the fifth one in 32-bit arithmetic.
    /// </remarks>
    [Theory]
    [InlineData(2)]
    [InlineData(214_748_366)]
    [InlineData(int.MaxValue)]
    public async Task GetPoisonedAsync_OverTwoOutboxes_APagePastTheLast_IsEmptyAndStillCounts(int number)
    {
        for (var minute = 0; minute < 3; minute++)
        {
            await GivenMessageAsync("TrainerCreated", Recorded.AddMinutes(minute), attempts: MaxAttempts);
            await GivenMessageAsync("TrainingSessionCanceled", Recorded.AddMinutes(minute), attempts: MaxAttempts, _otherContext);
        }

        var page = await _bothOutboxes.GetPoisonedAsync(new PageRequest { Page = number });

        page.Items.Should().BeEmpty();
        page.TotalCount.Should().Be(6);
        page.Page.Should().Be(number);
    }

    /// <summary>
    /// Requeue async, finds the message in whichever outbox holds it.
    /// </summary>
    [Fact]
    public async Task RequeueAsync_FindsTheMessageInWhicheverOutboxHoldsIt()
    {
        var poisoned = await GivenMessageAsync("TrainingSessionCanceled", Recorded, attempts: MaxAttempts, _otherContext);

        var result = await _bothOutboxes.RequeueAsync(poisoned.Id);

        ErrorCodesOf(result).Should().BeEmpty();
        _otherContext.ChangeTracker.Clear();
        var stored = await _otherContext.Set<OutboxMessage>().SingleAsync(message => message.Id == poisoned.Id);
        stored.Attempts.Should().Be(0, "the budget is given back in the outbox that held the message");
    }

    /// <summary>
    /// Requeue async, a message neither outbox holds, is refused as not found.
    /// </summary>
    [Fact]
    public async Task RequeueAsync_AMessageNeitherOutboxHolds_IsRefusedAsNotFound()
    {
        var result = await _bothOutboxes.RequeueAsync(Guid.CreateVersion7());

        ErrorCodesOf(result).Should().Equal([ErrorCodes.NotFound]);
    }

    private static IReadOnlyList<ErrorCode> ErrorCodesOf(Shared.Common.Results.Result result) =>
        result.Match(
            () => [],
            errors => (IReadOnlyList<ErrorCode>)[.. errors.Select(error => error.ErrorCode)]);

    private async Task<OutboxMessage> GivenMessageAsync(
        string name,
        DateTime occurredOnUtc,
        int attempts,
        OutboxOnlyContext? outbox = null,
        bool delivered = false)
    {
        var context = outbox ?? _context;
        var message = new OutboxMessage(Guid.CreateVersion7(), name, 1, "{}", occurredOnUtc);

        for (var attempt = 0; attempt < attempts; attempt++)
        {
            message.RecordFailure("nobody could read it", occurredOnUtc, TimeSpan.FromSeconds(30));
        }

        if (delivered)
        {
            message.MarkProcessed(occurredOnUtc.AddMinutes(1));
        }

        context.Set<OutboxMessage>().Add(message);
        await context.SaveChangesAsync();

        return message;
    }

    private async Task GivenDeliveryAsync(OutboxMessage message, string consumerName, OutboxOnlyContext? outbox = null)
    {
        var context = outbox ?? _context;

        context.Set<OutboxMessageConsumer>().Add(
            new OutboxMessageConsumer(message.Id, consumerName, Recorded.AddMinutes(1)));

        await context.SaveChangesAsync();
    }
}
