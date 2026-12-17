using System.Globalization;
using System.Runtime.CompilerServices;

namespace TrainingHub.Blazor.Client.Tests;

/// <summary>
/// Runs this suite under the invariant culture, whatever the machine's own.
/// </summary>
/// <remarks>
/// Every fact here that is not about language reads the neutral words and the invariant formats,
/// which is what the CI runner gives it. A developer whose machine speaks French ran half the
/// suite red: the localizer answered in French, and the facts expected the neutral English. The
/// facts that are about language still set the culture they test, and restore it.
/// </remarks>
internal static class InvariantTestCulture
{
    /// <summary>Sets the invariant culture as the default of every thread, before any test runs.</summary>
    [ModuleInitializer]
    internal static void Pin()
    {
        CultureInfo.DefaultThreadCurrentCulture = CultureInfo.InvariantCulture;
        CultureInfo.DefaultThreadCurrentUICulture = CultureInfo.InvariantCulture;
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
        CultureInfo.CurrentUICulture = CultureInfo.InvariantCulture;
    }
}
