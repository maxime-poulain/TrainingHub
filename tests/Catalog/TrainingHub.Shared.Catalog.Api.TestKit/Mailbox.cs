namespace TrainingHub.Shared.Catalog.Api.TestKit;

/// <summary>
/// Reads back what the fixture's mail server received.
/// </summary>
/// <remarks>
/// Shared by every suite that proves an email path, because the alternative is each of them
/// carrying its own copy of the same poll loop and its own idea of how long delivery may take.
/// <para>
/// Polling is the honest shape here, as it is for the outbox proofs: the delivery worker is a real
/// background loop and the SMTP hop is a real network hop. The mailbox belongs to one fixture and is
/// never emptied, so a message is found by its recipient, unique to a test, and its subject.
/// </para>
/// </remarks>
public static class Mailbox
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(15);

    /// <summary>
    /// Polls until a message addressed to <paramref name="recipient"/> and titled
    /// <paramref name="subject"/> arrives, and answers its plain-text body. Fails with what the
    /// mailbox actually held when the message does not arrive in time.
    /// </summary>
    /// <remarks>
    /// The subject is part of the match rather than a later assertion because one address
    /// legitimately receives more than one message — the old contact address got a welcome before
    /// it got its warning, and a suspended trainer got a welcome before their notice.
    /// </remarks>
    /// <param name="factory">The suite's fixture.</param>
    /// <param name="recipient">The address the message must be addressed to.</param>
    /// <param name="subject">The subject line the message must carry.</param>
    public static async Task<string> WaitForEmailAsync(IMailboxSource factory, string recipient, string subject)
    {
        ArgumentNullException.ThrowIfNull(factory);

        var started = DateTime.UtcNow;
        IReadOnlyList<ReceivedEmail> lastSeen = [];

        while (DateTime.UtcNow - started < Timeout)
        {
            lastSeen = factory.ReceivedEmails;

            var match = Match(lastSeen, recipient, subject);

            if (match is not null)
            {
                return match.Text;
            }

            await Task.Delay(100);
        }

        throw new InvalidOperationException(
            $"No message addressed to '{recipient}' with subject '{subject}' arrived within {Timeout.TotalSeconds}s. " +
            Describe(lastSeen));
    }

    /// <summary>
    /// Watches for a while and answers whether such a message ever arrived.
    /// </summary>
    /// <remarks>
    /// The shape a negative proof needs, and it costs what a negative proof costs: the full budget,
    /// spent on purpose. A message that has not arrived yet and one that will never arrive look
    /// identical at every earlier instant, so the only honest way to assert the second is to give
    /// delivery the same time the positive proofs get and find nothing.
    /// <para>
    /// It is worth spending only where nothing arriving is the decision itself: the release that
    /// ADR 0052 says earns no fact at all, and the honeypot that ADR 0082 says earns a success and
    /// no message — each indistinguishable, at every earlier instant, from one whose message is
    /// merely slow.
    /// </para>
    /// </remarks>
    /// <param name="factory">The suite's fixture.</param>
    /// <param name="recipient">The address no message must be addressed to.</param>
    /// <param name="subject">The subject line no message must carry.</param>
    public static async Task<bool> NothingEverArrivesAsync(IMailboxSource factory, string recipient, string subject)
    {
        ArgumentNullException.ThrowIfNull(factory);

        var started = DateTime.UtcNow;

        while (DateTime.UtcNow - started < Timeout)
        {
            if (Match(factory.ReceivedEmails, recipient, subject) is not null)
            {
                return false;
            }

            await Task.Delay(100);
        }

        return true;
    }

    private static ReceivedEmail? Match(
        IReadOnlyList<ReceivedEmail> mailbox, string recipient, string subject) =>
        mailbox.FirstOrDefault(message =>
            message.Subject == subject && message.To.Contains(recipient, StringComparer.Ordinal));

    private static string Describe(IReadOnlyList<ReceivedEmail> mailbox) =>
        mailbox.Count == 0
            ? "The mailbox is empty."
            : $"The mailbox holds {mailbox.Count}: " + string.Join("; ", mailbox.Select(message =>
                $"To={string.Join(",", message.To)} Subject='{message.Subject}'")) + ".";
}
