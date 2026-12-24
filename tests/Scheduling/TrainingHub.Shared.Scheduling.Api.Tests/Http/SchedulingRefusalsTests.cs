using AwesomeAssertions;
using TrainingHub.Shared.Api.Tests.Http;
using TrainingHub.Shared.Common.Errors;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using Xunit;

namespace TrainingHub.Shared.Scheduling.Api.Tests.Http;

/// <summary>
/// Behavior covered for Scheduling's refusals in the language of the person who reads them (LNG-10).
/// </summary>
public sealed class SchedulingRefusalsTests
{
    /// <summary>
    /// A second invitation, a reconfirmation that lost a race and a declined class each have a code of
    /// their own, so each is translated without rewriting the sentences other refusals share.
    /// </summary>
    public static TheoryData<ErrorCode, string, string> RefusalsWithTheirOwnCode { get; } =
        new()
        {
            { TrainingSessionErrorCodes.AlreadyInvited, "en", "This member already holds an invitation." },
            { TrainingSessionErrorCodes.AlreadyInvited, "fr", "Ce membre a déjà reçu une invitation." },
            { TrainingSessionErrorCodes.AlreadyInvited, "ru", "Этот участник уже получил приглашение." },
            { EnrollmentErrorCodes.ReconfirmationOutdated, "en", "The schedule or enrollment changed. Review your enrollment." },
            { EnrollmentErrorCodes.ReconfirmationOutdated, "fr", "L’horaire ou l’inscription a changé. Consultez votre inscription." },
            { EnrollmentErrorCodes.ReconfirmationOutdated, "ru", "Расписание или запись изменились. Проверьте свою запись." },
            { EnrollmentErrorCodes.ProposalChanged, "en", "The date of this class changed since you read it. Review the latest one before answering." },
            { EnrollmentErrorCodes.ProposalChanged, "fr", "La date de cette séance a changé depuis que vous l’avez lue. Consultez la plus récente avant de répondre." },
            { EnrollmentErrorCodes.ProposalChanged, "ru", "Дата этого занятия изменилась с тех пор, как вы её видели. Проверьте последнюю дату, прежде чем отвечать." },
            { EnrollmentErrorCodes.NothingToDecline, "en", "Only a class moved since you enrolled, before it began, can be declined." },
            { EnrollmentErrorCodes.NothingToDecline, "fr", "Seule une séance déplacée depuis votre inscription, avant d’avoir commencé, peut être refusée." },
            { EnrollmentErrorCodes.NothingToDecline, "ru", "Отказаться можно только от занятия, которое перенесли после вашей записи и до его начала." },
            { EnrollmentErrorCodes.DeclineTooLate, "en", "This class has started. It can no longer be declined." },
            { EnrollmentErrorCodes.DeclineTooLate, "fr", "Cette séance a commencé. Elle ne peut plus être refusée." },
            { EnrollmentErrorCodes.DeclineTooLate, "ru", "Это занятие уже началось. Отказаться от него больше нельзя." },
            { EnrollmentErrorCodes.OccurrenceDeclined, "en", "You already declined this class. Your seat for it was given back." },
            { EnrollmentErrorCodes.OccurrenceDeclined, "fr", "Vous avez déjà refusé cette séance. Votre place y a été rendue." },
            { EnrollmentErrorCodes.OccurrenceDeclined, "ru", "Вы уже отказались от этого занятия. Ваше место на нём освобождено." }
        };

    /// <summary>
    /// A refusal with its own code, is read in each language.
    /// </summary>
    [Theory]
    [MemberData(nameof(RefusalsWithTheirOwnCode))]
    public void ARefusalWithItsOwnCode_IsReadInEachLanguage(ErrorCode code, string language, string sentence)
        => LocalizedProblem.For(language, new Error(code, "As authored.")).Detail.Should().Be(sentence);

    /// <summary>
    /// A commitment conflict, keeps the interval of the private refusal in each language.
    /// </summary>
    [Theory]
    [InlineData("en", "You already have a commitment")]
    [InlineData("fr", "Vous avez déjà un engagement")]
    [InlineData("ru", "У вас уже есть занятие")]
    public void ACommitmentConflict_KeepsTheInterval(string language, string beginning)
    {
        const string interval = "2026-03-10T09:00Z/2026-03-10T11:00Z";
        var problem = LocalizedProblem.For(language, new Error(TrainingSessionErrorCodes.CommitmentConflict, interval));

        problem.Detail.Should().StartWith(beginning).And.Contain(interval);
        problem.DomainErrors().Single().ErrorMessage.Should().Be(problem.Detail);
    }

    /// <summary>
    /// A day in a refusal, is written the way its language writes it.
    /// </summary>
    [Theory]
    [InlineData("en", "02:30 does not exist in Brussels on 2027-03-28: the clocks move forward that night.")]
    [InlineData("fr", "02:30 n’existe pas à Bruxelles le 28/03/2027 : l’heure avance cette nuit-là.")]
    [InlineData("ru", "Времени 02:30 в Брюсселе 28.03.2027 не существует: в эту ночь часы переводят вперёд.")]
    public void ADayInARefusal_IsWrittenTheWayItsLanguageWritesIt(string language, string sentence)
    {
        var time = new TimeOnly(2, 30);
        var day = new DateOnly(2027, 3, 28);

        LocalizedProblem.For(language, new Error(
                TrainingSessionErrorCodes.LocalTimeDoesNotExist,
                $"{time:HH\\:mm} does not exist in Brussels on {day:yyyy-MM-dd}: the clocks move forward that night."))
            .Detail.Should().Be(sentence);
    }
}
