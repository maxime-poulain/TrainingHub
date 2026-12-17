# 0133 — Build the images beside the tests, one runner per image

- **Status:** Accepted
- **Amends:** [0065](0065-ship-every-host-as-an-image-and-build-them-in-the-pipeline.md)
- **Date:** 2026-12-17

## Context

ADR 0065 put the three images in the pipeline, as the last step of `Build & Test`. Each image was
built one after the other, after the build and the unit tests. It kept them in that job on purpose:

> The images are steps of the existing job rather than a job of their own, and ADR 0047 is why. A
> separate job would need a job-level `if` to honor the delegation that stops a commit being built
> twice — and a job skipped that way still posts a check GitHub reads as passing.

The cost of that choice is now measured. On the push run of
[maxime-poulain/TrainingHub#193](https://github.com/maxime-poulain/TrainingHub/pull/193), `Build & Test`
took about nine minutes:

| Step | Duration |
|---|---|
| Restore, cache, client regeneration | about 1 minute |
| Build | 67 s |
| Unit tests (2,285 tests, 15 suites) | 48 s |
| Images, three builds one after another | 380 s |

Two thirds of the job was the images, and nothing in the job reads them. No test needs an image:
the integration suites host the APIs in memory, and Testcontainers starts only SQL Server,
SeaweedFS and Mailpit. Each Dockerfile is multi-stage and builds from source, so it depends neither
on the job's build nor on its tests.

The check a reviewer waits on therefore turned green six minutes after the tests had answered. The
owner of the repository read that as unit tests slower than the integration suite, whose whole job
took six minutes.

## Decision

**The images are built in a job of their own, one runner per image, beside the build and the tests
rather than after them.**

- **`images` is a second job of `ci.yml`, with a matrix of the three Dockerfiles.**
  - Each runner builds one image with `docker build`, and nothing is pushed, as before.
  - `fail-fast` is off, so one broken Dockerfile does not hide whether the other two still build.
  - The job only reads: `contents: read`, plus `actions: read` for the delegation.
- **Every job decides, in a step, whether to build or to adopt the push run's build.**
  - The decision of ADR 0047 moves, unchanged, into a local composite action,
    `.github/actions/build-or-adopt`, and both jobs call it as their second step.
  - Neither job carries a job-level `if`, so neither can post a check that is green for a build that
    never ran.
  - A delegating job adopts the push run's whole verdict, and that verdict includes the images.
- **The checkout comes first, unconditionally.** A job can run an action of this repository only
  once the repository is on disk. A delegating run now pays for a checkout it does not use, a few
  seconds.
- **`Build & Test` goes back to a twenty-minute budget**, which it had before ADR 0065. The image
  job keeps thirty.
- **No layer cache, as before.** ADR 0068 stands, and `TheImageBuild_CarriesNoLayerCache` still
  reads the whole workflow.

## Consequences

- **The tests answer when they finish.** `Build & Test` should take about three minutes rather than
  nine. The images, built in parallel, should take as long as the slowest of the three, rather than
  the sum of all three.
- **The runner minutes are about the same, and slightly more.** Three image runners each pay for a
  checkout and their own restore, as the single job did. A delegating pull-request run now keeps
  four runners waiting for the push run instead of one: each polls the API, and none of them builds.
- **The required checks change on GitHub.** `CI / Build & Test` was the only required check, and
  it covered the images. The images now report as `CI / Image (DDD)`, `CI / Image (DDDWithCqrs)`
  and `CI / Image (BFF)`. Branch protection must name them, or a broken Dockerfile can be merged.
  That setting lives on GitHub, not in this repository, and no rule can see it.
- **The delegation is written once.** Before this record it was one script inside one job; a second
  job would have needed a copy, and the copies would have drifted. `NoDelegatedBuild_IsTakenOnTrust`
  now reads the action for its two conditions, and the workflow for every job calling it.

## Alternatives considered

**Keep the images where they were.** It preserves the reason ADR 0065 gave, and nothing else.
Rejected: that reason is answered by deciding in a step, which `Build & Test` already did. The
price of keeping them was six minutes on every check a reviewer waits on.

**One `images` job building the three in sequence.** One check instead of three, and the tests
freed all the same. Rejected: the job would still take six minutes and change little about when
the pipeline finishes. Three runners cost the same minutes and finish in the time of the slowest.

**Build the images on `master` only, or on demand.** Saves the six minutes on every branch.
Rejected: ADR 0065 exists because a Dockerfile rotted while nothing built it, and a branch is where
a change to a host's project graph breaks a restore stage. Finding that out after the merge is the
failure that record ended.

**Copy the delegation script into the second job.** No composite action, and each job reads top to
bottom. Rejected: two copies of the step that keeps a check honest are two places to fix the next
time it needs fixing, and a rule could only compare the copies by text.

## Verification

- **`TheImages_AreBuiltBesideTheTests_NotAfterThem`** reads `ci.yml` on both sides of the `images`
  job. `Build & Test` must run no `docker build`, and the `images` job must build from a matrix, one
  Dockerfile per runner. It was made to fail by putting a `docker build` step back at the end
  of `Build & Test`, where ADR 0065 had the images.
- **`NoDelegatedBuild_IsTakenOnTrust`** now counts the jobs of `ci.yml` against the jobs that call
  the action, and reads the action for the commit it looks up and the conclusion it requires. It was
  made to fail by removing the delegation step from the `images` job.
