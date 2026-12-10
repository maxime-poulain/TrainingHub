using TrainingHub.Shared.Domain.Errors;

namespace TrainingHub.Shared.Domain.Tests.Helpers;

/// <summary>
/// Two codes for the suite of the base classes to fail with.
/// </summary>
/// <remarks>
/// An <see cref="Error"/> cannot be built without a code, and this suite references the base
/// classes alone: the general codes are the application layer's and every other code belongs to
/// an aggregate, so neither is in reach from here — which is the point of where they live
/// (ADR 0108). These two name no owner and no meaning; a test that needs a second code to tell
/// from the first has one.
/// </remarks>
public static class SampleErrorCodes
{
    /// <summary>A code.</summary>
    public static readonly ErrorCode One = new("Sample.One");

    /// <summary>A different code.</summary>
    public static readonly ErrorCode Other = new("Sample.Other");
}
