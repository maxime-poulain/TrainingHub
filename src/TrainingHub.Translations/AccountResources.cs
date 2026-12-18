namespace TrainingHub.Translations;

/// <summary>
/// Marker for the account doors' own sentences, as the API answers them: its refusals at sign-in,
/// registration, recovery, verification, erasure and becoming a trainer, and the refusals of
/// ASP.NET Core Identity the product can meet.
/// </summary>
/// <remarks>
/// The API's surface, beside the domain's refusals (<see cref="DomainErrorResources"/>) and the
/// contracts' (<see cref="ValidationResources"/>). Identity's refusals are keyed by Identity's own
/// error codes, <c>DuplicateUserName</c>, <c>PasswordTooShort</c>, which the API keeps on the wire;
/// the API's own sentences are keyed by name (ADR 0158).
/// </remarks>
public sealed class AccountResources;
