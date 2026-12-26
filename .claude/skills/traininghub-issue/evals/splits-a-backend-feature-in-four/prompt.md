---
tags: [skill-creator]
max_turns: 20
timeout_seconds: 600
allowed_tools: [Read, Glob, Grep, Skill]
---

Write the Feature issue. Four agents will build it, all on the backend.

A participant can ask for a certificate of participation once their session is completed, the trainer
approves it, the participant downloads it, and an email tells them that it is ready. Today nothing
exists. Rules: only a participant marked present in every class can ask, one request per enrollment,
and the email leaves once, on approval.

The states (requested, approved), the `CertificateApproved` fact and the format of the document are
agreed. Requesting and approving both store the request in the same new table. I want one pull
request per piece of work.

Everything here is invented for this exercise: take the facts as checked, search nothing, publish
nothing, and show me the text.
