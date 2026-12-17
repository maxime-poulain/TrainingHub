namespace TrainingHub.Shared.Infrastructure.Email;

/// <summary>
/// The public origin every link an email carries is built on.
/// </summary>
/// <remarks>
/// The API writes links a browser will open, and the origin a browser talks to is the BFF's: an
/// address the API cannot derive from anything it knows about itself, so it is configuration, like
/// the relay mail leaves through (ADR 0084). One address for every link — the reset link, the
/// verification link and the training a notice names — because they are pages of the one site, and
/// a deployment that moved one and not the others would be a broken deployment, not a choice
/// (ADR 0137).
/// </remarks>
public sealed class PublicSiteOptions
{
    /// <summary>
    /// The configuration section these options are bound from.
    /// </summary>
    public const string SectionName = "PublicSite";

    /// <summary>
    /// The public origin of the web application, such as <c>https://localhost:7067</c>.
    /// </summary>
    /// <remarks>
    /// Required, with no default on purpose: a host that guessed one would mail people links into
    /// the wrong deployment, and the moment to hear about the gap is start-up rather than the first
    /// email. The committed Development value names the BFF run from an IDE, and the compose file
    /// overrides it for the containerized stack.
    /// </remarks>
    public string BaseAddress { get; set; } = null!;

    /// <summary>
    /// The absolute address of a page of the site.
    /// </summary>
    /// <param name="pathAndQuery">The page, from its leading slash, such as <c>/catalog</c>.</param>
    /// <returns>The address a browser opens.</returns>
    public string LinkTo(string pathAndQuery) => $"{BaseAddress.TrimEnd('/')}{pathAndQuery}";
}
