using TrainingHub.Shared.Application.Accounts;
using TrainingHub.Shared.Application.Queries;
using TrainingHub.Shared.Common.Pagination;
using TrainingHub.Shared.Scheduling.Application.Dtos.Enrollments;
using TrainingHub.Shared.Scheduling.Application.Queries;

namespace TrainingHub.Shared.Scheduling.Application.Projections;

/// <summary>Limit trainer searches and history pages to the participant information permitted by ENR-38.</summary>
public static class ParticipantHistoryProjections
{
    /// <summary>Filter before counting so an unrelated namesake never changes the visible total.</summary>
    public static async Task<PagedResult<EnrolledParticipantDto>> SearchAsync(
        string firstname, string lastname, PageRequest paging, IAccountSearch accounts, DateTimeOffset now,
        Func<IReadOnlyCollection<UserId>, DateTimeOffset, CancellationToken, Task<IReadOnlyCollection<UserId>>> findEnrolled,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(accounts);
        ArgumentNullException.ThrowIfNull(paging);
        ArgumentNullException.ThrowIfNull(findEnrolled);
        var page = new StreamingPage<EnrolledParticipantDto>(paging);
        await foreach (var batch in Namesakes.FindAsync(firstname, lastname, accounts.FindNamesAsync, cancellationToken))
        {
            var candidates = batch.Select(account => UserId.Create(account.UserId)).ToArray();
            var enrolled = await findEnrolled(candidates, now, cancellationToken);
            var ids = enrolled.Select(id => id.Value).ToHashSet();
            foreach (var account in batch.Where(account => ids.Contains(account.UserId)))
            {
                page.Include(new EnrolledParticipantDto
                {
                    ParticipantId = account.UserId,
                    Firstname = account.Firstname,
                    Lastname = account.Lastname
                });
            }
        }

        return page.ToPagedResult();
    }

    /// <summary>Read names from Identity and titles from the Catalog for this page only.</summary>
    public static async Task<PagedResult<ParticipantHistoryEntryDto>> ToHistoryAsync(
        this IAsyncEnumerable<ParticipantAssessment> assessments, Guid participantId, PageRequest paging,
        IAccountSearch accounts, IAccountNameStore names, ITrainerAccountQuery trainers, ITrainingTitleQuery titles,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(assessments);
        ArgumentNullException.ThrowIfNull(paging);
        ArgumentNullException.ThrowIfNull(accounts);
        ArgumentNullException.ThrowIfNull(names);
        ArgumentNullException.ThrowIfNull(trainers);
        ArgumentNullException.ThrowIfNull(titles);
        if (!await accounts.ExistsAsync(participantId, cancellationToken))
        {
            return new([], paging.Page, paging.PageSize, 0);
        }

        var page = new StreamingPage<ParticipantAssessment>(paging);
        await foreach (var assessment in assessments.WithCancellation(cancellationToken))
        {
            page.Include(assessment);
        }

        var pageResult = page.ToPagedResult();
        if (pageResult.Items.Count == 0)
        {
            return new([], paging.Page, paging.PageSize, pageResult.TotalCount);
        }

        var authors = await trainers.FindAccountIdsAsync(
            [.. pageResult.Items.Select(item => item.TrainerId.Value).Distinct()], cancellationToken);
        var trainingTitles = await titles.FindTitlesAsync(
            [.. pageResult.Items.Select(item => item.TrainingId.Value).Distinct()], cancellationToken);
        var holders = await names.FindManyAsync([.. authors.Values.Append(participantId).Distinct()], cancellationToken);
        if (!holders.TryGetValue(participantId, out var participant))
        {
            return new([], paging.Page, paging.PageSize, 0);
        }

        return pageResult.Map(item =>
        {
            var author = !item.IsExclusion && authors.TryGetValue(item.TrainerId.Value, out var accountId)
                ? holders.GetValueOrDefault(accountId)
                : null;
            return new ParticipantHistoryEntryDto
            {
                Participant = participant,
                Author = author,
                TrainingTitle = trainingTitles.GetValueOrDefault(item.TrainingId.Value),
                RecordedAt = item.RecordedAt,
                Score = item.Evaluation?.Score.Value,
                IsProvisional = item.IsProvisional,
                Comment = item.Evaluation?.Comment,
                Motives = item.Evaluation?.Motives ?? [],
                IsExclusion = item.IsExclusion,
                RefusalMotive = item.Refusal?.Name,
                RefusalExplanation = item.Refusal?.Explanation
            };
        });
    }
}
