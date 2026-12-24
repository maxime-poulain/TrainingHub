using System.Buffers;
using System.IO.Pipelines;
using System.Net;
using System.Net.Sockets;
using System.Text;
using MimeKit;

namespace TrainingHub.Shared.Catalog.Api.TestKit;

/// <summary>
/// One email, as it arrived.
/// </summary>
/// <param name="To">The addresses its <c>To</c> header names.</param>
/// <param name="Subject">Its subject line, decoded.</param>
/// <param name="Text">Its plain-text body, decoded.</param>
public sealed record ReceivedEmail(IReadOnlyList<string> To, string Subject, string Text);

/// <summary>
/// The far end of the email path: a listener on a free loopback port that speaks the part of SMTP
/// a sender needs to hand a message over, and keeps what it was handed in memory.
/// </summary>
/// <remarks>
/// The host under test runs its production adapter and its production probe against this listener
/// over a real connection, so what the suites prove is still what a relay would see (ADR 0217). It
/// offers no STARTTLS and no authentication, and it announces no extension, so the client encodes a
/// message for the oldest transport there is and an accent only survives if both ends agree on how.
/// <para>
/// A message is kept before it is acknowledged. A sender whose connection drops earlier is never
/// told the message was accepted, which is the one promise a mail server makes. Anything this class
/// does not understand, a command as much as an exception of its own, is refused on the wire and
/// remembered, and every later read of <see cref="Emails"/> fails with it: a defect here must not
/// look like an email the application forgot to send.
/// </para>
/// </remarks>
public sealed class SmtpReceiver : IAsyncDisposable
{
    private readonly TcpListener _listener = new(IPAddress.Loopback, port: 0);
    private readonly CancellationTokenSource _stopping = new();
    private readonly Lock _lock = new();
    private readonly List<ReceivedEmail> _emails = [];
    private readonly List<Exception> _faults = [];
    private readonly List<Task> _conversations = [];
    private readonly Task _accepting;

    /// <summary>
    /// Starts listening. A sender may connect as soon as the constructor returns.
    /// </summary>
    public SmtpReceiver()
    {
        _listener.Start();
        _accepting = AcceptAsync();
    }

    /// <summary>The address to connect to.</summary>
    public string Host { get; } = IPAddress.Loopback.ToString();

    /// <summary>The port to connect to, chosen by the system.</summary>
    public int Port => ((IPEndPoint)_listener.LocalEndpoint).Port;

    /// <summary>
    /// Every email received so far, the newest first.
    /// </summary>
    /// <exception cref="InvalidOperationException">The receiver met something it does not handle.</exception>
    public IReadOnlyList<ReceivedEmail> Emails
    {
        get
        {
            lock (_lock)
            {
                ThrowIfFaulted();
                return [.. _emails.AsEnumerable().Reverse()];
            }
        }
    }

    /// <summary>
    /// Stops listening, waits for the conversations under way to end, and fails when one of them
    /// went wrong, so that a defect surfaces even in a suite that never read an email.
    /// </summary>
    public async ValueTask DisposeAsync()
    {
        await _stopping.CancelAsync();
        await _accepting;

        Task[] conversations;

        lock (_lock)
        {
            conversations = [.. _conversations];
        }

        await Task.WhenAll(conversations);

        _listener.Dispose();
        _stopping.Dispose();

        lock (_lock)
        {
            ThrowIfFaulted();
        }
    }

    private void ThrowIfFaulted()
    {
        if (_faults.Count > 0)
        {
            throw new InvalidOperationException(
                "The suite's own SMTP receiver failed, so what it holds proves nothing: " +
                string.Join("; ", _faults.Select(fault => fault.Message)),
                new AggregateException(_faults));
        }
    }

    private void Remember(Exception fault)
    {
        lock (_lock)
        {
            _faults.Add(fault);
        }
    }

    private async Task AcceptAsync()
    {
        try
        {
            while (true)
            {
                var client = await _listener.AcceptTcpClientAsync(_stopping.Token);

                lock (_lock)
                {
                    _conversations.Add(ConverseAsync(client));
                }
            }
        }
        catch (OperationCanceledException)
        {
            // Disposed: nobody else is expected.
        }
        catch (Exception exception)
        {
            Remember(exception);
        }
    }

    private async Task ConverseAsync(TcpClient client)
    {
        // Off the accept loop, which holds the lock while it starts this.
        await Task.Yield();

        using (client)
        {
            try
            {
                await ConverseAsync(client.GetStream(), _stopping.Token);
            }
            catch (OperationCanceledException)
            {
                // Disposed while a sender was still connected.
            }
            catch (IOException)
            {
                // The sender hung up. It was told of every message kept, or it will send it again.
            }
            catch (Exception exception)
            {
                Remember(exception);
            }
        }
    }

    private async Task ConverseAsync(NetworkStream stream, CancellationToken cancellationToken)
    {
        var reader = PipeReader.Create(stream);
        var hasSender = false;
        var hasRecipient = false;

        await ReplyAsync("220 localhost");

        while (await ReadLineAsync(reader, cancellationToken) is { } command)
        {
            switch (command.Split(' ', 2)[0].ToUpperInvariant())
            {
                case "EHLO" or "RSET":
                    (hasSender, hasRecipient) = (false, false);
                    await ReplyAsync("250 localhost");
                    break;

                case "MAIL":
                    (hasSender, hasRecipient) = (true, false);
                    await ReplyAsync("250 OK");
                    break;

                case "RCPT" when hasSender:
                    hasRecipient = true;
                    await ReplyAsync("250 OK");
                    break;

                case "DATA" when hasRecipient:
                    await ReplyAsync("354 End with a line that holds a single dot");

                    if (await ReadMessageAsync(reader, cancellationToken) is not { } message)
                    {
                        return;
                    }

                    Keep(message);
                    (hasSender, hasRecipient) = (false, false);
                    await ReplyAsync("250 OK");
                    break;

                case "NOOP":
                    await ReplyAsync("250 OK");
                    break;

                case "QUIT":
                    await ReplyAsync("221 localhost");
                    return;

                default:
                    Remember(new InvalidOperationException($"it was sent '{command}', which it does not handle there"));
                    await ReplyAsync("503 Not handled");
                    break;
            }
        }

        async Task ReplyAsync(string reply) =>
            await stream.WriteAsync(Encoding.ASCII.GetBytes(reply + "\r\n"), cancellationToken);
    }

    private void Keep(MimeMessage message)
    {
        var email = new ReceivedEmail(
            [.. message.To.Mailboxes.Select(mailbox => mailbox.Address)],
            message.Subject ?? "",
            message.TextBody ?? throw new InvalidOperationException($"'{message.Subject}' has no plain-text body"));

        lock (_lock)
        {
            _emails.Add(email);
        }
    }

    /// <summary>
    /// Reads up to the line that holds a single dot, taking off the dot a sender adds to every
    /// line that begins with one. Answers nothing when the sender hangs up before that line.
    /// </summary>
    private static async Task<MimeMessage?> ReadMessageAsync(PipeReader reader, CancellationToken cancellationToken)
    {
        using var content = new MemoryStream();

        while (await ReadLineAsync(reader, cancellationToken) is { } line)
        {
            if (line == ".")
            {
                content.Position = 0;
                return await MimeMessage.LoadAsync(content, cancellationToken);
            }

            content.Write(Encoding.Latin1.GetBytes(line.StartsWith('.', StringComparison.Ordinal) ? line[1..] : line));
            content.Write("\r\n"u8);
        }

        return null;
    }

    /// <summary>
    /// Reads one line, without its ending. Latin-1 maps every byte to one character and back, so a
    /// line survives the trip whatever it is encoded in. Answers nothing once the sender hung up,
    /// even over a last line it did not finish.
    /// </summary>
    private static async Task<string?> ReadLineAsync(PipeReader reader, CancellationToken cancellationToken)
    {
        while (true)
        {
            var result = await reader.ReadAsync(cancellationToken);
            var buffer = result.Buffer;

            if (TryTakeLine(ref buffer, out var line))
            {
                reader.AdvanceTo(buffer.Start);
                return line;
            }

            reader.AdvanceTo(buffer.Start, buffer.End);

            if (result.IsCompleted)
            {
                return null;
            }
        }
    }

    private static bool TryTakeLine(ref ReadOnlySequence<byte> buffer, out string? line)
    {
        var bytes = new SequenceReader<byte>(buffer);

        if (!bytes.TryReadTo(out ReadOnlySequence<byte> taken, "\r\n"u8))
        {
            line = null;
            return false;
        }

        line = Encoding.Latin1.GetString(taken);
        buffer = buffer.Slice(bytes.Position);
        return true;
    }
}
