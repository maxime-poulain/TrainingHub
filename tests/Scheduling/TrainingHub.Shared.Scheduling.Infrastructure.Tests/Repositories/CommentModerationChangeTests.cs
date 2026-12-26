using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using Moq;
using TrainingHub.Shared.Application.Accounts;
using TrainingHub.Shared.Application.Queries;
using TrainingHub.Shared.Common;
using TrainingHub.Shared.Common.Errors;
using TrainingHub.Shared.Common.Pagination;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.Scheduling.Application.Changes;
using TrainingHub.Shared.Scheduling.Application.Dtos.CommentReports;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.AuthorSearchAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.FeedbackAnswerAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.FeedbackRightAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.RemovedAnswerAggregate;
using TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;
using TrainingHub.Shared.Scheduling.Infrastructure.Queries;
using TrainingHub.Shared.Scheduling.Infrastructure.Repositories;
using TrainingHub.Shared.Scheduling.Infrastructure.Tests.Helpers;
using TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore;
using Xunit;

namespace TrainingHub.Shared.Scheduling.Infrastructure.Tests.Repositories;

/// <summary>
/// ENR-115 to ENR-119 and ENR-122. Reporting a comment, deciding about it and looking for its author, each request with its own
/// tracked session, just as at the two HTTP boundaries (ADR 0222, ADR 0225).
/// </summary>
public class CommentModerationChangeTests : IAsyncLifetime
{
    private const string Insult = "What an idiot.";
    private static readonly DateTimeOffset CompletedAt = Moments.Now.AddDays(31);
    private static readonly UserId Ada = UserId.Generate();
    private static readonly UserId Grace = UserId.Generate();

    private readonly Mock<ICurrentUserService> _user = new();
    private readonly Mock<ITrainingTitleQuery> _titles = new();
    private readonly Mock<IAccountNameStore> _names = new();
    private SchedulingStore _store = null!;
    private DateTimeOffset _now = CompletedAt;

    /// <summary>What the save meets when somebody else was first: the version of the answer, or an index.</summary>
    public static TheoryData<Exception> LostRaces =>
    [
        new ConcurrencyConflictException("lost", new InvalidOperationException()),
        new UniqueConstraintViolationException("lost", new InvalidOperationException())
    ];

    /// <summary>Builds the database and signs an administrator in.</summary>
    public async Task InitializeAsync()
    {
        _store = await SchedulingStore.CreateAsync();
        SignInAs(Ada);
        _titles.Setup(query => query.FindTitlesAsync(It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((IReadOnlyCollection<Guid> ids, CancellationToken _) => ids.ToDictionary(id => id, _ => "Advanced C#"));
        _names.Setup(names => names.FindManyAsync(It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Dictionary<Guid, AccountHolderName>
            {
                [Ada.Value] = new("Ada", "Lovelace"),
                [Grace.Value] = new("Grace", "Hopper")
            });
    }

    /// <summary>Closes the database.</summary>
    public async Task DisposeAsync() => await _store.DisposeAsync();

    /// <summary>AC-ENR-97. A reported comment waits with its text, its subject and its ground, and stays where it is.</summary>
    [Fact]
    public async Task AReport_Waits_AndLeavesTheComment()
    {
        var answer = await AnswerAsync(Insult, "Too theoretical.");

        (await ReportAsync(answer.TrainingCommentId.Value, "Discriminatory")).ShouldBeSuccess();

        (await PageAsync("Pending")).Items.Should().ContainSingle().Which.Should().BeEquivalentTo(new
        {
            Subject = "Training",
            TrainingTitle = "Advanced C#",
            Comment = "Too theoretical.",
            Ground = "Discriminatory",
            ReportedAt = CompletedAt,
            Status = "Pending",
            DecidedBy = (string?)null,
            DecidedAt = (DateTimeOffset?)null
        });
        (await StoredAsync()).Should().ContainSingle().Which.TrainingReview.Comment.Should().Be("Too theoretical.");
    }

    /// <summary>
    /// ENR-116. A second report of a waiting comment is a success that writes nothing, so nobody can keep the
    /// administration from deciding.
    /// </summary>
    [Fact]
    public async Task ASecondReport_WritesNothing()
    {
        var answer = await AnswerAsync(Insult);
        (await ReportAsync(answer.TrainerCommentId.Value)).ShouldBeSuccess();

        (await ReportAsync(answer.TrainerCommentId.Value, "Discriminatory", new InvalidOperationException("Nothing to save.")))
            .ShouldBeSuccess();

        (await PageAsync(null)).Items.Should().ContainSingle().Which.Ground.Should().Be("Insulting");
    }

    /// <summary>ENR-115. An unknown ground, a comment nobody wrote and one that lost the race are refused.</summary>
    [Fact]
    public async Task AReportWithoutAGroundOrAComment_IsRefused()
    {
        var answer = await AnswerAsync(Insult);

        (await ReportAsync(answer.TrainerCommentId.Value, "LowRating")).ShouldContainError(FeedbackAnswerErrorCodes.UnknownGround);
        (await ReportAsync(answer.TrainingCommentId.Value)).ShouldContainError(ErrorCodes.NotFound);
        (await ReportAsync(Guid.NewGuid())).ShouldContainError(ErrorCodes.NotFound);

        (await PageAsync(null)).TotalCount.Should().Be(0);
    }

    /// <summary>AC-ENR-99. A report or a decision that loses a race is a conflict, and nothing of it is kept.</summary>
    /// <param name="lost">What the save meets.</param>
    [Theory]
    [MemberData(nameof(LostRaces))]
    public async Task ALostRace_IsAConflict(Exception lost)
    {
        var answer = await AnswerAsync(Insult);
        (await ReportAsync(answer.TrainerCommentId.Value, saveFails: lost)).ShouldContainError(ErrorCodes.ConcurrencyConflict);
        (await PageAsync(null)).TotalCount.Should().Be(0);
        var report = await ReportedAsync(answer);

        (await DecideAsync(report.Id, "Removed", report.RowVersion, lost)).ShouldContainError(ErrorCodes.ConcurrencyConflict);

        (await ReadAsync(report.Id))!.Status.Should().Be("Pending");
        (await StoredAsync()).Should().ContainSingle();
        (await RemovedAsync()).Should().BeEmpty();
        (await RightAsync(answer.Author)).Should().BeNull("the warning would leave in the save of the removal");
    }

    /// <summary>
    /// AC-ENR-98. The removal takes the whole answer away, stars included, keeps it for the administration with who
    /// decided, and warns the author, in the same save. The report keeps its address.
    /// </summary>
    [Fact]
    public async Task ARemoval_TakesTheWholeAnswer_AndKeepsItForTheAdministration()
    {
        var answer = await AnswerAsync(Insult, "Too theoretical.");
        var report = await ReportedAsync(answer);
        report.OtherComment.Should().Be("Too theoretical.");
        _now = CompletedAt.AddDays(2);

        (await DecideAsync(report.Id, "Removed", report.RowVersion)).ShouldBeSuccess();

        (await StoredAsync()).Should().BeEmpty();
        (await ReadAsync(report.Id)).Should().BeEquivalentTo(new
        {
            report.Id,
            Subject = "Trainer",
            TrainingTitle = "Advanced C#",
            Comment = Insult,
            OtherComment = "Too theoretical.",
            Ground = "Insulting",
            ReportedAt = CompletedAt,
            Status = "Removed",
            DecidedBy = "Ada Lovelace",
            DecidedAt = _now
        });
        (await PageAsync("Removed")).Items.Should().ContainSingle().Which.Id.Should().Be(report.Id);
        (await PageAsync(null)).TotalCount.Should().Be(0);
        (await RemovedAsync()).Should().Equal(answer.Author);
        FeedbackRight.ActiveWarnings(await RightAsync(answer.Author), _now).Should().ContainSingle().Which.DecidedAt.Should().Be(_now);
        (await ReportAsync(answer.TrainerCommentId.Value)).ShouldContainError(ErrorCodes.NotFound);
    }

    /// <summary>ENR-117. A comment that is kept stays, its author too, and it cannot be reported again as it stands.</summary>
    [Fact]
    public async Task AKeptComment_ChangesNothingForItsAuthor()
    {
        var answer = await AnswerAsync("Too theoretical.");
        var report = await ReportedAsync(answer);

        (await DecideAsync(report.Id, "Kept", report.RowVersion)).ShouldBeSuccess();

        (await ReadAsync(report.Id)).Should().BeEquivalentTo(new { Comment = "Too theoretical.", Status = "Kept" });
        (await StoredAsync()).Single().TrainerReview.Comment.Should().Be("Too theoretical.");
        (await RemovedAsync()).Should().BeEmpty();
        (await ReportAsync(answer.TrainerCommentId.Value)).ShouldContainError(FeedbackAnswerErrorCodes.CommentKept);
    }

    /// <summary>
    /// ENR-117, ENR-118. Two comments of one answer are one warning, and the other report goes with the answer. The next
    /// answer of the same author is their second warning.
    /// </summary>
    [Fact]
    public async Task EachRemovedAnswer_IsOneWarning()
    {
        var member = UserId.Generate();
        var first = await AnswerAsync(Insult, "Idiots, all of them.", member);
        (await ReportAsync(first.TrainingCommentId.Value)).ShouldBeSuccess();
        var other = (await PageAsync(null)).Items.Single();
        (await ReportAsync(first.TrainerCommentId.Value)).ShouldBeSuccess();
        var report = (await PageAsync(null)).Items.Single(waiting => waiting.Id != other.Id);
        (await DecideAsync(report.Id, "Removed", report.RowVersion)).ShouldBeSuccess();

        (await PageAsync(null)).TotalCount.Should().Be(0);
        (await DecideAsync(other.Id, "Removed", other.RowVersion)).ShouldContainError(ErrorCodes.NotFound);
        (await RemovedAsync()).Should().Equal(member);
        FeedbackRight.ActiveWarnings(await RightAsync(member), _now).Should().ContainSingle();

        var next = await ReportedAsync(await AnswerAsync(Insult, member: member));
        (await DecideAsync(next.Id, "Removed", next.RowVersion)).ShouldBeSuccess();
        (await RemovedAsync()).Should().Equal(member, member);
        FeedbackRight.ActiveWarnings(await RightAsync(member), _now).Should().HaveCount(2);
    }

    /// <summary>
    /// AC-ENR-120. A removal at the exact end of the first of two warnings is saved, and leaves two of them. Three in all
    /// were given, so a number of its own for each would have refused it.
    /// </summary>
    [Fact]
    public async Task ARemovalAtTheEndOfAWarning_IsSaved_AndSuspendsNothing()
    {
        var member = UserId.Generate();
        await RemoveOneAsync(member, CompletedAt);
        await RemoveOneAsync(member, CompletedAt.AddDays(31));

        await RemoveOneAsync(member, CompletedAt.AddDays(90));

        var right = await RightAsync(member);
        FeedbackRight.ActiveWarnings(right, _now).Select(warning => warning.DecidedAt)
            .Should().Equal(CompletedAt.AddDays(31), CompletedAt.AddDays(90));
        FeedbackRight.SuspendedUntil(right, _now).Should().BeNull();
    }

    /// <summary>
    /// AC-ENR-121. The third active warning suspends. A fourth answer removed meanwhile is gone all the same, and gives no
    /// warning. One removed when the suspension ends gives the first of a new series.
    /// </summary>
    [Fact]
    public async Task ARemovalDuringASuspension_GivesNoWarning()
    {
        var member = UserId.Generate();
        var end = CompletedAt.AddDays(2 + 90);
        for (var day = 0; day < 3; day++)
        {
            await RemoveOneAsync(member, CompletedAt.AddDays(day));
        }

        await RemoveOneAsync(member, CompletedAt.AddDays(40));

        (await RemovedAsync()).Should().HaveCount(4);
        (await StoredAsync()).Should().BeEmpty();
        var right = await RightAsync(member);
        FeedbackRight.ActiveWarnings(right, _now).Should().HaveCount(3);
        FeedbackRight.SuspendedUntil(right, _now).Should().Be(end);

        await RemoveOneAsync(member, end);

        right = await RightAsync(member);
        FeedbackRight.ActiveWarnings(right, end).Should().ContainSingle().Which.EndsAt.Should().Be(end.AddDays(90));
        FeedbackRight.SuspendedUntil(right, end).Should().BeNull();
    }

    /// <summary>ENR-122. A comment whose author retention forgot is removed all the same, and nobody loses anything.</summary>
    [Fact]
    public async Task TheRemovalOfAForgottenAuthorsComment_BindsNobody()
    {
        var report = await ReportedAsync(await AnswerAsync(Insult));
        await using (var context = _store.OpenSession())
        {
            var repository = new FeedbackAnswerRepository(context);
            var stored = (await repository.GetByReportAsync(CommentReportId.Create(report.Id)))!;
            stored.UnlinkAuthor().ShouldBeSuccess();
            repository.Update(stored);
            await new SchedulingUnitOfWork(context).SaveChangesAsync();
        }

        (await DecideAsync(report.Id, "Removed", report.RowVersion)).ShouldBeSuccess();

        (await RemovedAsync()).Should().Equal([null]);
        await using var read = _store.OpenSession();
        (await read.FeedbackRights.AsNoTracking().AnyAsync()).Should().BeFalse();
        (await SearchAsync(report.Id, "Complaint 12.")).ShouldContainError(AuthorSearchErrorCodes.AuthorForgotten);
    }

    /// <summary>
    /// AC-ENR-99. A decision on an older version, a second one, one nobody can take and one on no report are refused.
    /// </summary>
    [Fact]
    public async Task ADecisionOutOfTurn_IsRefused()
    {
        var report = await ReportedAsync(await AnswerAsync(Insult));

        (await DecideAsync(report.Id, "Removed", [9, 9])).ShouldContainError(ErrorCodes.ConcurrencyConflict);
        (await DecideAsync(report.Id, "Pending", report.RowVersion)).ShouldContainError(FeedbackAnswerErrorCodes.UnknownDecision);
        (await DecideAsync(Guid.NewGuid(), "Kept", report.RowVersion)).ShouldContainError(ErrorCodes.NotFound);
        (await ReadAsync(report.Id))!.Status.Should().Be("Pending");

        (await DecideAsync(report.Id, "Kept", report.RowVersion)).ShouldBeSuccess();
        var decided = (await ReadAsync(report.Id))!;
        (await DecideAsync(report.Id, "Removed", decided.RowVersion)).ShouldContainError(FeedbackAnswerErrorCodes.ReportAlreadyDecided);

        var removed = await ReportedAsync(await AnswerAsync(Insult));
        (await DecideAsync(removed.Id, "Removed", removed.RowVersion)).ShouldBeSuccess();
        (await DecideAsync(removed.Id, "Kept", removed.RowVersion)).ShouldContainError(FeedbackAnswerErrorCodes.ReportAlreadyDecided);
    }

    /// <summary>
    /// AC-ENR-101. The administrator who gives a reason reads the author, and everybody in the administration reads that
    /// they asked, when and why. Another administrator asks for themselves.
    /// </summary>
    [Fact]
    public async Task ASearch_IsRecorded_AndAnswersWhoeverMadeIt()
    {
        var answer = await AnswerAsync(Insult);
        var report = await ReportedAsync(answer);
        (await DecideAsync(report.Id, "Removed", report.RowVersion)).ShouldBeSuccess();
        var first = (await SearchAsync(report.Id, " Complaint 12. ")).ShouldBeSuccess();
        _now = _now.AddHours(1);
        SignInAs(Grace);
        var second = (await SearchAsync(report.Id, "Repeated insults.")).ShouldBeSuccess();

        (await FindAsync(report.Id, second)).Should().Be(new FoundAuthorDto(answer.Author.Value));
        (await FindAsync(report.Id, first)).Should().BeNull("somebody else made that search");
        (await FindAsync(Guid.NewGuid(), second)).Should().BeNull();
        (await FindAsync(report.Id, Guid.NewGuid())).Should().BeNull();
        SignInAs(Ada);
        (await FindAsync(report.Id, first))!.MemberId.Should().Be(answer.Author.Value);

        (await ReadAsync(report.Id))!.Searches.Should().Equal(
            new AuthorSearchDto { RequestedBy = "Grace Hopper", RequestedAt = _now, Reason = "Repeated insults." },
            new AuthorSearchDto { RequestedBy = "Ada Lovelace", RequestedAt = _now.AddHours(-1), Reason = "Complaint 12." });
    }

    /// <summary>AC-ENR-101. Without a reason, for a comment that stands or for no report, nothing is found or recorded.</summary>
    [Fact]
    public async Task ASearchWithoutAReasonOrARemoval_IsRefused()
    {
        var report = await ReportedAsync(await AnswerAsync(Insult));
        (await SearchAsync(report.Id, "Complaint 12.")).ShouldContainError(AuthorSearchErrorCodes.CommentNotRemoved);
        (await DecideAsync(report.Id, "Removed", report.RowVersion)).ShouldBeSuccess();

        (await SearchAsync(report.Id, "  ")).ShouldContainError(AuthorSearchErrorCodes.InvalidReason);
        (await SearchAsync(Guid.NewGuid(), "Complaint 12.")).ShouldContainError(ErrorCodes.NotFound);

        (await ReadAsync(report.Id))!.Searches.Should().BeEmpty();
    }

    /// <summary>
    /// AC-ENR-103. An author who deletes the answer before any decision leaves no report to decide on or read and nobody
    /// to find, and is not warned.
    /// </summary>
    [Fact]
    public async Task AnAnswerDeletedByItsAuthor_LeavesNothingToDecideOrFind()
    {
        var waiting = await ReportedAsync(await AnswerAsync(Insult));

        await using (var context = _store.OpenSession())
        {
            var repository = new FeedbackAnswerRepository(context);
            repository.Delete((await repository.GetByReportAsync(CommentReportId.Create(waiting.Id)))!);
            await new SchedulingUnitOfWork(context).SaveChangesAsync();
        }

        (await DecideAsync(waiting.Id, "Removed", waiting.RowVersion)).ShouldContainError(ErrorCodes.NotFound);
        (await SearchAsync(waiting.Id, "Complaint 13.")).ShouldContainError(ErrorCodes.NotFound);
        (await ReadAsync(waiting.Id)).Should().BeNull();
        (await PageAsync(null)).TotalCount.Should().Be(0);
        (await RemovedAsync()).Should().BeEmpty();
        await using var read = _store.OpenSession();
        (await read.Set<CommentReport>().AsNoTracking().AnyAsync()).Should().BeFalse();
    }

    /// <summary>
    /// ENR-119. Once the account is erased, a search made before finds nobody, and only the record that it was made remains.
    /// </summary>
    [Fact]
    public async Task ARemovedAnswerErasedWithItsAccount_LeavesNobodyToFind()
    {
        var report = await ReportedAsync(await AnswerAsync(Insult));
        (await DecideAsync(report.Id, "Removed", report.RowVersion)).ShouldBeSuccess();
        var search = (await SearchAsync(report.Id, "Complaint 12.")).ShouldBeSuccess();

        await using (var context = _store.OpenSession())
        {
            var repository = new RemovedAnswerRepository(context);
            repository.Delete((await repository.GetByIdAsync(RemovedAnswerId.Create(report.Id)))!);
            await new SchedulingUnitOfWork(context).SaveChangesAsync();
        }

        (await ReadAsync(report.Id)).Should().BeNull();
        (await FindAsync(report.Id, search)).Should().BeNull();
        (await SearchAsync(report.Id, "Complaint 13.")).ShouldContainError(ErrorCodes.NotFound);
        await using var read = _store.OpenSession();
        (await read.AuthorSearches.AsNoTracking().CountAsync()).Should().Be(1);
    }

    /// <summary>The reports that wait come oldest first, and the decided ones the latest decision first, page by page.</summary>
    [Fact]
    public async Task ThePages_FollowTheWorkOfTheAdministration()
    {
        var reports = new List<Guid>();
        for (var day = 0; day < 6; day++)
        {
            var answer = await AnswerAsync($"Insult {day}.");
            _now = CompletedAt.AddDays(day);
            (await ReportAsync(answer.TrainerCommentId.Value)).ShouldBeSuccess();
            reports.Add((await PageAsync(null)).Items[^1].Id);
        }

        foreach (var (id, decision) in new[] { (reports[1], "Kept"), (reports[3], "Removed"), (reports[0], "Kept"), (reports[2], "Removed") })
        {
            _now = _now.AddHours(1);
            (await DecideAsync(id, decision, (await ReadAsync(id))!.RowVersion)).ShouldBeSuccess();
        }

        (await PageAsync(" ")).Items.Select(report => report.Id).Should().Equal(reports[4], reports[5]);
        (await PageAsync("Kept")).Items.Select(report => report.Id).Should().Equal(reports[0], reports[1]);
        (await PageAsync("Removed")).Items.Select(report => report.Id).Should().Equal(reports[2], reports[3]);
        foreach (var (status, last) in new[] { ("Pending", 5), ("Kept", 1), ("Removed", 3) })
        {
            var second = await PageAsync(status, new PageRequest { Page = 2, PageSize = 1 });
            second.TotalCount.Should().Be(2);
            second.Items.Should().ContainSingle().Which.Id.Should().Be(reports[last]);
        }
    }

    /// <summary>Report a comment through this suite's stack.</summary>
    protected virtual Task<Result> ReportAsync(CommentModerationChange change, Guid commentId, string ground)
    {
        ArgumentNullException.ThrowIfNull(change);
        return change.ReportAsync(commentId, ground, CancellationToken.None);
    }

    /// <summary>Decide about a report through this suite's stack.</summary>
    protected virtual Task<Result> DecideAsync(CommentModerationChange change, Guid commentReportId, string decision, byte[] version)
    {
        ArgumentNullException.ThrowIfNull(change);
        return change.DecideAsync(commentReportId, decision, version, CancellationToken.None);
    }

    /// <summary>Record a search through this suite's stack.</summary>
    protected virtual async Task<Result<Guid>> SearchAsync(CommentModerationChange change, Guid commentReportId, string reason)
    {
        ArgumentNullException.ThrowIfNull(change);
        var id = AuthorSearchId.Generate();
        var result = await change.SearchAuthorAsync(id, commentReportId, reason, CancellationToken.None);
        return result.Match(() => Result<Guid>.Success(id.Value), Result<Guid>.Failure);
    }

    /// <summary>Page the reports through this suite's stack.</summary>
    protected virtual Task<PagedResult<CommentReportDto>> PageAsync(CommentReportQuery query, string? status, PageRequest paging)
    {
        ArgumentNullException.ThrowIfNull(query);
        return query.GetPageAsync(status, paging);
    }

    /// <summary>Read a report through this suite's stack.</summary>
    protected virtual Task<CommentReportDto?> ReadAsync(CommentReportQuery query, Guid commentReportId)
    {
        ArgumentNullException.ThrowIfNull(query);
        return query.GetByIdAsync(commentReportId);
    }

    /// <summary>Read what a search found through this suite's stack.</summary>
    protected virtual Task<FoundAuthorDto?> FindAsync(
        FoundAuthorQuery query, ICurrentUserService caller, Guid commentReportId, Guid authorSearchId)
    {
        ArgumentNullException.ThrowIfNull(query);
        ArgumentNullException.ThrowIfNull(caller);
        return query.GetBySearchAsync(commentReportId, authorSearchId, caller.UserId);
    }

    private void SignInAs(UserId administrator) => _user.SetupGet(user => user.UserId).Returns(administrator.Value);

    private async Task<FeedbackAnswer> AnswerAsync(string onTheTrainer, string? onTheTraining = null, UserId? member = null)
    {
        var surveyed = await PublishedSessions.SurveyedAsync(_store, TrainerId.Generate(), 1, CompletedAt, member);
        return await PublishedSessions.AnswerAsync(
            _store, surveyed, surveyed.Present[0], CompletedAt, onTheTrainer, trainingComment: onTheTraining);
    }

    private async Task<CommentReportDto> ReportedAsync(FeedbackAnswer answer)
    {
        (await ReportAsync(answer.TrainerCommentId.Value)).ShouldBeSuccess();
        return (await PageAsync("Pending")).Items.Single();
    }

    // Somebody reports a comment of this member, and an administrator removes the answer at that instant.
    private async Task RemoveOneAsync(UserId member, DateTimeOffset at)
    {
        _now = at;
        var report = await ReportedAsync(await AnswerAsync(Insult, member: member));
        (await DecideAsync(report.Id, "Removed", report.RowVersion)).ShouldBeSuccess();
    }

    private Task<Result> ReportAsync(Guid commentId, string ground = "Insulting", Exception? saveFails = null)
        => ChangeAsync(change => ReportAsync(change, commentId, ground), saveFails);

    private Task<Result> DecideAsync(Guid report, string decision, byte[] version, Exception? saveFails = null)
        => ChangeAsync(change => DecideAsync(change, report, decision, version), saveFails);

    private Task<Result<Guid>> SearchAsync(Guid report, string reason) => ChangeAsync(change => SearchAsync(change, report, reason));

    private async Task<TResult> ChangeAsync<TResult>(Func<CommentModerationChange, Task<TResult>> request, Exception? saveFails = null)
    {
        await using var context = _store.OpenSession();
        ISchedulingUnitOfWork unitOfWork = saveFails is null ? new SchedulingUnitOfWork(context) : new FailingUnitOfWork(saveFails);

        return await request(new CommentModerationChange(
            new FeedbackAnswerRepository(context), new RemovedAnswerRepository(context), new FeedbackRightRepository(context),
            new AuthorSearchRepository(context), _user.Object, unitOfWork, new ManualClock(_now)));
    }

    private async Task<PagedResult<CommentReportDto>> PageAsync(string? status, PageRequest? paging = null)
    {
        await using var context = _store.OpenSession();
        return await PageAsync(Reports(context), status, paging ?? new PageRequest());
    }

    private async Task<CommentReportDto?> ReadAsync(Guid report)
    {
        await using var context = _store.OpenSession();
        return await ReadAsync(Reports(context), report);
    }

    private async Task<FoundAuthorDto?> FindAsync(Guid report, Guid search)
    {
        await using var context = _store.OpenSession();
        return await FindAsync(new FoundAuthorQuery(context), _user.Object, report, search);
    }

    private CommentReportQuery Reports(SchedulingDbContext context) => new(context, _titles.Object, _names.Object);

    private async Task<List<FeedbackAnswer>> StoredAsync()
    {
        await using var context = _store.OpenSession();
        return await context.FeedbackAnswers.AsNoTracking().ToListAsync();
    }

    // The author each removed answer still names.
    private async Task<List<UserId?>> RemovedAsync()
    {
        await using var context = _store.OpenSession();
        return [.. (await context.RemovedAnswers.AsNoTracking().ToListAsync()).Select(removed => removed.Author)];
    }

    private async Task<FeedbackRight?> RightAsync(UserId member)
    {
        await using var context = _store.OpenSession();
        return await new FeedbackRightRepository(context).GetByMemberAsync(member);
    }

    /// <summary>A unit of work whose save never goes through.</summary>
    private sealed class FailingUnitOfWork(Exception exception) : ISchedulingUnitOfWork
    {
        public Task<int> SaveChangesAsync(CancellationToken cancellationToken = default) => Task.FromException<int>(exception);
    }
}
