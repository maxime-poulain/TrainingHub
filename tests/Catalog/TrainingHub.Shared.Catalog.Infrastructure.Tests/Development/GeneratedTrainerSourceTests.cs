using AwesomeAssertions;
using TrainingHub.Shared.Catalog.Application.Development;
using TrainingHub.Shared.Catalog.Application.Factories;
using TrainingHub.Shared.Catalog.Infrastructure.Development;
using TrainingHub.Shared.Common.Results;
using Xunit;

namespace TrainingHub.Shared.Catalog.Infrastructure.Tests.Development;

/// <summary>
/// What the development endpoint draws (ADR 0219).
/// </summary>
public sealed class GeneratedTrainerSourceTests
{
    private readonly GeneratedTrainerSource _source = new();

    /// <summary>
    /// Draw, many trainers, each offers between one and four trainings under distinct titles.
    /// </summary>
    [Fact]
    public void Draw_ManyTrainers_GivesEachOneToFourDistinctTrainings()
    {
        var drawn = _source.Draw(500);

        drawn.Should().HaveCount(500);
        drawn.Should().OnlyContain(trainer => trainer.Trainings.Count >= IGeneratedTrainerSource.MinimumTrainingsPerTrainer
            && trainer.Trainings.Count <= IGeneratedTrainerSource.MaximumTrainingsPerTrainer);
        drawn.Should().OnlyContain(trainer =>
            trainer.Trainings.Select(training => training.Title).Distinct().Count() == trainer.Trainings.Count);
    }

    /// <summary>
    /// Draw, two calls, name different accounts, so each call adds new people.
    /// </summary>
    [Fact]
    public void Draw_TwoCalls_NameDifferentAccounts()
    {
        var names = _source.Draw(50).Concat(_source.Draw(50)).Select(trainer => trainer.Username);

        names.Should().OnlyHaveUniqueItems();
    }

    /// <summary>
    /// Draw, whatever is drawn, is accepted by the value objects.
    /// </summary>
    [Fact]
    public void Draw_WhatIsDrawn_IsAcceptedByTheValueObjects()
    {
        foreach (var trainer in _source.Draw(200))
        {
            Accepted(TrainerProfileFactory.Create(trainer.Firstname, trainer.Lastname, trainer.Email, trainer.Bio));

            foreach (var training in trainer.Trainings)
            {
                Accepted(TrainingDetailsFactory.Create(
                    training.Title, training.Description, training.Prerequisites,
                    training.AcquiredSkills, training.Topics, null));
            }
        }
    }

    /// <summary>
    /// Draw, no trainer asked for, is a programming error.
    /// </summary>
    [Fact]
    public void Draw_NoTrainer_Throws() =>
        _source.Invoking(source => source.Draw(0)).Should().Throw<ArgumentOutOfRangeException>();

    private static void Accepted<T>(Result<T> result) =>
        result.Match(_ => true, _ => false).Should().BeTrue();
}
