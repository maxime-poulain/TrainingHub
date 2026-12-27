#!/usr/bin/env python3
"""Refuse a pull request whose description names no issue.

Every piece of work becomes an issue before its pull request opens, and the pull request closes it or
links it. Nothing else notices when that step is forgotten: the change builds, its tests pass, and the
backlog never hears of it. No line stands for a missing issue, since a reason can always be found and
this check cannot judge one: a guide or a refactoring gets its issue too.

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

REFUSAL = (
    "This description names no issue. Write `Closes #<number>.` when the branch finishes the issue, or "
    "link the issue when it delivers a part of it. Work that has no issue yet gets one first, a guide "
    "or a refactoring included: publish it, then name it here."
)


def names_an_issue(text, repository):
    """Tell whether `text` closes an issue or links one of `repository`.

    A bare `#474` is not enough, since it may name another pull request.
    """
    link = rf"https://github\.com/{re.escape(repository)}/issues/[1-9]\d*\b"
    return bool(CLOSED.search(text) or re.search(link, text, re.IGNORECASE))


def accepts(description, repository):
    """Tell whether what GitHub renders of a description names its issue."""
    return names_an_issue(HIDDEN.sub("", description.replace("\r\n", "\n")), repository)


def main():
    event = json.load(sys.stdin.buffer)

    # GitHub sends null, not an empty text, for a description nobody wrote.
    description = event["pull_request"]["body"] or ""

    if accepts(description, event["repository"]["full_name"]):
        print("The description names its issue.")
        return 0

    print(f"::error title=No linked issue::{REFUSAL}")
    return 1


if __name__ == "__main__":
    sys.exit(main())
