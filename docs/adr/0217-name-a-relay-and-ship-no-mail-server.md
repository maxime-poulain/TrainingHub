# 0217 — Name a relay and ship no mail server

- **Status:** Accepted
- **Amends:** [0031](0031-send-email-over-smtp-and-prove-it-against-a-real-server.md), [0075](0075-give-the-bare-compose-up-to-the-developer.md)
- **Date:** 2026-12-24

## Context

ADR 0031 sends every email through MailKit, to whatever server the `Smtp` section names, and adds a
Mailpit container to have one at hand. That container served two readers. A developer opened its
page to read what the application had sent. The integration suites started another copy and read
the messages back through its HTTP API.

The application never needed it. `SmtpEmailSender` speaks to a relay, and a relay is what a
deployment names. A developer who wants real delivery names one in `appsettings.Local.json`
(ADR 0035). The repository's owner decided that the container has no use left.

What the suites need is smaller than a mail server with a page and an API. They need the far end of
one SMTP conversation, and what arrived there. ADR 0031 refused a substitute for `IEmailSender`
because it proves nothing about delivery, and that argument stands.

## Decision

**The hosts deliver through a relay somebody names, and this repository ships no mail server, not
even for a developer or a test.**

- **A developer names a relay in `appsettings.Local.json`.** The file is git-ignored, so the
  credentials stay on the machine. The committed Development files describe a relay on `localhost`
  that wants STARTTLS, and hold no credential.
- **The compose file passes the relay by name alone.** Both API services list every `Smtp__` variable
  without a value, and docker compose fills them from the shell or from a `.env` file. Git ignores
  that file and the Docker build context excludes it. A variable nobody set is not passed at all, and
  the committed settings apply.
- **Without a relay the hosts run, and the emails wait.** Each one is retried on the outbox's schedule
  (ADR 0033) and then becomes a poison message an administrator can requeue (ADR 0061). `/health/ready`
  answers `Unhealthy` while the relay cannot be reached (ADR 0037).
- **The suites receive over SMTP themselves.** `SmtpReceiver`, in the TestKit, is a listener on a free
  loopback port that lives as long as its fixture. The production `SmtpEmailSender` and
  `SmtpReachability` run against it over a real connection. It keeps a message before acknowledging
  it, and refuses and remembers anything it does not handle, so that the next read of the mailbox
  fails rather than show one email less.
- **The suites state every `Smtp` key.** The hosts under test run as Development, so a key left out
  would come from a file that describes somebody's relay.

## Consequences

- **No local inbox is left.** Without a relay, a developer cannot open a verification link or a
  reset link. The administrator and the sample accounts are created verified and need neither.
- **A relay delivers for real.** An email to a made-up address leaves the machine and bounces, where
  a sink kept it. The sample catalog (ADR 0079) sends about a hundred and eighty, welcomes and
  notices of sanctions, all to `@traininghub.local`, so it is not to be run against a real relay.
- **The bare `docker compose up` starts three dependencies:** SQL Server, SeaweedFS and the Aspire
  Dashboard. The integration suites start two containers instead of three.
- **This repository owns a small SMTP server.** It is test code that speaks seven commands, and one
  more thing to maintain. It offers neither STARTTLS nor authentication, so the suites prove neither:
  they did not before either, and only a real relay does.

## Alternatives considered

**Keep Mailpit.** It shows every message on a page, costs a developer nothing and never writes to a
real person. Rejected: nobody is left to read that page, and it made the local setup differ from
production exactly where ADR 0031 wants them alike.

**Keep it for the suites alone.** No server to write, and an SMTP implementation somebody else
tests. Rejected: it keeps a third image to pull from a registry that throttles, and an HTTP API to
read, for the half-dozen replies MailKit waits for.

**Take an SMTP server from a package.** SmtpServer and netDumbster exist for this. Rejected: a
dependency to follow for some three hundred lines, comments included, and what it does with a
command it does not know would be its decision rather than this suite's.

**Register a recording `IEmailSender` in the suites.** The shortest by far. Rejected for ADR 0031's
reason: the adapter, its options and the readiness probe would leave the suites.

## Verification

Three rules of `EmailDeliveryRules` defend this record.

- `NoLivingFile_NamesAMailServer` reads every file of the repository but the records, for the names
  of eight development mail servers. It failed on the README, the compose file, the workflows and
  every other place that still told a reader to look into Mailpit.
- `TheComposeFile_PassesTheRelayByNameAlone` compares the `Smtp__` lines of both API services with
  the properties of `SmtpOptions`. It failed while the compose file gave the relay's host a value and
  passed no credentials.
- `TheRelaysVariables_NeverLeaveTheMachine` reads both ignore files. It was made to fail by taking
  `.env` out of `.gitignore`.

The email facts of the TestKit prove the delivery on both hosts, as they did before.
`EmailTest.EmailsSentAtTheSameTime_EachArriveWhole_ThroughRealSmtp` holds the receiver to several
connections at once and to lines that begin with a dot. It was made to fail by leaving the doubled
dot in place. `EmailTest.AReceiverThatMeetsWhatItDoesNotHandle_FailsTheRead` proves that a defect is
loud.
