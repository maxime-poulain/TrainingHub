#!/usr/bin/env python3
"""Refuse a pull request whose description names no issue and does not say why.

A bug somebody reports becomes an issue before it is corrected, and the pull request closes it. Nothing
else notices when that step is forgotten: the correction builds, its tests pass, and the backlog never
hears of the bug. Work that has no issue on purpose, such as a guide or a refactoring, says so in one
line that a reviewer can read.

The event GitHub writes comes through the standard input, never on the command line: anybody who opens
a pull request chooses its description, and a shell would run what it holds.

Usage: check-pull-request-issue.py < "$GITHUB_EVENT_PATH"
"""

import json
import re
import sys

# What GitHub does not render as text is no answer: a comment, or an example in code. A comment or a
# block that nobody closed hides everything after it. One pattern looks for the three at once, because
# the one that opens first wins: `<!--` quoted in code opens no comment.
HIDDEN = re.compile(
    r"(?:<!--(?:(?!-->).)*(?:-->)?)|(?:^```(?:(?!^```).)*(?:^```)?)|(?:`[^`\n]*`)",
    re.DOTALL | re.MULTILINE,
)

# The keywords GitHub documents, followed by a number.
CLOSED = re.compile(r"\b(?:close[sd]?|fix(?:e[sd])?|resolve[sd]?):? #[1-9]\d*\b", re.IGNORECASE)

EXCUSE = re.compile(r"^No issue:[ \t]*[^\s<]", re.IGNORECASE | re.MULTILINE)

REFUSAL = (
    "This description names no issue. Write `Closes #<number>.` when the branch finishes the issue, or "
    "link the issue when it delivers a part of it. Without an issue, start a line with `No issue:` and "
    "give the reason. A reported bug always has one: publish it, then name it here."
)


def names_an_issue(text, repository):
    """Tell whether `text` closes an issue or links one of `repository`.

    A bare `#474` is not enough, since it may name another pull request.
    """
    link = rf"https://github\.com/{re.escape(repository)}/issues/[1-9]\d*\b"
    return bool(CLOSED.search(text) or re.search(link, text, re.IGNORECASE))


def accepts(description, repository):
    """Tell whether a description names its issue, or says why it has none."""
    text = HIDDEN.sub("", description.replace("\r\n", "\n"))
    return names_an_issue(text, repository) or bool(EXCUSE.search(text))


def main():
    event = json.load(sys.stdin.buffer)

    # GitHub sends null, not an empty text, for a description nobody wrote.
    description = event["pull_request"]["body"] or ""

    if accepts(description, event["repository"]["full_name"]):
        print("The description names its issue, or says why it has none.")
        return 0

    print(f"::error title=No linked issue::{REFUSAL}")
    return 1


if __name__ == "__main__":
    sys.exit(main())
