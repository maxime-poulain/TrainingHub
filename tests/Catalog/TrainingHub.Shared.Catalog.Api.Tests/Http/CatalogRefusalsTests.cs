using AwesomeAssertions;
using TrainingHub.Shared.Api.Tests.Http;
using TrainingHub.Shared.Catalog.Domain.Aggregates.TrainerAggregate;
using TrainingHub.Shared.Catalog.Domain.Aggregates.TrainingAggregate;
using TrainingHub.Shared.Common.Errors;
using Xunit;

namespace TrainingHub.Shared.Catalog.Api.Tests.Http;

/// <summary>
/// Behavior covered for the Catalog's refusals in the language of the person who reads them (LNG-10).
/// </summary>
public sealed class CatalogRefusalsTests
{
    /// <summary>
    /// A full catalog, says how many trainings it holds, in each language.
    /// </summary>
    [Theory]
    [InlineData("en", "A trainer cannot publish more than 10 trainings.")]
    [InlineData("fr", "Un formateur ne peut pas publier plus de 10 formations.")]
    [InlineData("ru", "Преподаватель не может опубликовать больше 10 тренингов.")]
    public void AFullCatalog_SaysHowManyTrainingsItHolds_InEachLanguage(string language, string sentence)
        => LocalizedProblem.For(language, new Error(
                TrainingErrorCodes.CatalogFull,
                $"A trainer cannot publish more than {Training.MaximumPerTrainer} trainings."))
            .Detail.Should().Be(sentence);

    /// <summary>
    /// A withheld training, says which action it refuses.
    /// </summary>
    [Theory]
    [InlineData("This training has been withheld and its owner cannot publish it.", "Cette formation a été bloquée et son propriétaire ne peut pas la publier.")]
    [InlineData("This training has been withheld and its owner cannot delete it.", "Cette formation a été bloquée et son propriétaire ne peut pas la supprimer.")]
    [InlineData("This training has been withheld and cannot be transferred.", "Cette formation a été bloquée et ne peut pas être transférée.")]
    public void AWithheldTraining_SaysWhichActionItRefuses(string authored, string sentence)
        => LocalizedProblem.For("fr", new Error(TrainingErrorCodes.Withheld, authored)).Detail.Should().Be(sentence);

    /// <summary>
    /// An unreadable photo, is refused in each language.
    /// </summary>
    [Theory]
    [InlineData("en", "This photo cannot be read: the file is damaged. Choose another one.")]
    [InlineData("fr", "Cette photo est illisible : le fichier est endommagé. Choisissez-en une autre.")]
    [InlineData("ru", "Не удалось прочитать это фото: файл повреждён. Выберите другое.")]
    public void AnUnreadablePhoto_IsRefusedInEachLanguage(string language, string sentence)
        => LocalizedProblem.For(language, new Error(TrainerErrorCodes.PhotoUnreadable, "As authored."))
            .Detail.Should().Be(sentence);
}
