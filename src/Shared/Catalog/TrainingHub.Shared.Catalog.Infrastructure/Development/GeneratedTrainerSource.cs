using System.Diagnostics.CodeAnalysis;
using TrainingHub.Shared.Catalog.Application.Development;

namespace TrainingHub.Shared.Catalog.Infrastructure.Development;

/// <summary>
/// Makes up trainers out of the written corpus of <see cref="DevelopmentCatalog"/> (ADR 0219).
/// </summary>
/// <remarks>
/// Unlike <see cref="DevelopmentDataset"/>, nothing here is deterministic: each call is asked to
/// add people who were not there, so every account name ends in a random suffix.
/// </remarks>
public sealed class GeneratedTrainerSource : IGeneratedTrainerSource
{
    /// <inheritdoc />
    [SuppressMessage("Security", "S2245:Make sure that using this pseudorandom number generator is safe here",
        Justification = "Nothing drawn here protects anything: it picks names and sentences for a development database.")]
    public IReadOnlyList<GeneratedTrainer> Draw(int trainers)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(trainers);

        var random = Random.Shared;
        var drawn = new List<GeneratedTrainer>(trainers);

        for (var index = 0; index < trainers; index++)
        {
            var area = Pick(DevelopmentCatalog.Areas, random);
            var firstname = Pick(DevelopmentCatalog.Firstnames, random);
            var lastname = Pick(DevelopmentCatalog.Lastnames, random);
            var username = $"trainer.{Guid.NewGuid():N}"[..20];

            var size = random.Next(
                IGeneratedTrainerSource.MinimumTrainingsPerTrainer,
                IGeneratedTrainerSource.MaximumTrainingsPerTrainer + 1);

            var trainings = area.Blueprints
                .OrderBy(_ => random.Next())
                .Take(size)
                .Select(blueprint => new GeneratedTraining(
                    blueprint.Title,
                    blueprint.Description,
                    blueprint.Prerequisites,
                    blueprint.AcquiredSkills,
                    blueprint.Topics))
                .ToList();

            drawn.Add(new GeneratedTrainer(
                username,
                $"{username}@traininghub.local",
                firstname,
                lastname,
                $"{Pick(area.Biographies, random)} {Pick(DevelopmentCatalog.TeachingNotes, random)}",
                trainings));
        }

        return drawn;
    }

    private static T Pick<T>(IReadOnlyList<T> items, Random random) => items[random.Next(items.Count)];
}
