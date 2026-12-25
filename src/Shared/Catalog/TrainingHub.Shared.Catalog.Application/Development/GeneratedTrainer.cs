namespace TrainingHub.Shared.Catalog.Application.Development;

/// <summary>
/// One made-up trainer and what they offer, as raw values the domain has yet to judge.
/// </summary>
/// <param name="Username">The name the account signs in with.</param>
/// <param name="Email">The address of the account, and the trainer's contact address.</param>
/// <param name="Firstname">The person's first name.</param>
/// <param name="Lastname">The person's last name.</param>
/// <param name="Bio">How the trainer presents themselves.</param>
/// <param name="Trainings">What the trainer offers, one to four of them.</param>
public sealed record GeneratedTrainer(
    string Username,
    string Email,
    string Firstname,
    string Lastname,
    string Bio,
    IReadOnlyList<GeneratedTraining> Trainings);

/// <summary>
/// One made-up training, as raw values the domain has yet to judge.
/// </summary>
/// <param name="Title">Its title, distinct among its trainer's.</param>
/// <param name="Description">What it is about.</param>
/// <param name="Prerequisites">What a participant needs beforehand.</param>
/// <param name="AcquiredSkills">What a participant leaves with.</param>
/// <param name="Topics">The names of the topics it is filed under.</param>
public sealed record GeneratedTraining(
    string Title,
    string Description,
    string Prerequisites,
    string AcquiredSkills,
    IReadOnlyList<string> Topics);
