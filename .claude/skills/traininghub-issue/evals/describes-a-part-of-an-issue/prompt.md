---
tags: [skill-creator]
max_turns: 40
timeout_seconds: 900
allowed_tools: [Read, Glob, Grep, Skill, Bash]
---

Commit 3b0d1f2 is a branch ready for review. Write the title and the description of its pull request and
show them to me. Publish nothing and run no test.

It delivers criteria 22 to 26 of https://github.com/maxime-poulain/TrainingHub/issues/471, "Let
participants rate and comment on the trainer and the training after a session". The public pages and the
reports of comments come later. The criteria:

22. Given a survey that closes on June 22 at 10:00 and an invited participant who has not answered, when
    it is June 21 at 10:00, then they receive one email in their language, with the deadline and a link to
    the form.
23. Given a participant who has already answered, or whose mark was corrected to absent, when the
    reminders leave, then they receive nothing.
24. Given a reminder already sent, when the sending runs again, then nobody receives a second one.
25. Given a participant who deleted their answer, when the reminders leave, then they receive one like
    anybody who has not answered.
26. Given a reminder that could not leave before the closing, when it is due to be sent again, then
    nothing is sent.

The verification report says: tree 1111111111111111111111111111111111111111, Release build with 0
warnings, 5,888 unit, bUnit and architecture tests passed. The integration suites did not run, because
Docker was not available.
