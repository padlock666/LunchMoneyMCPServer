# Implementation plan

Implement the [initial design](design.md) in three milestones.

1. **Complete.** Stdio host, Refit client, and tool contracts verified end to end against the in-memory backend.
2. Implement profile enforcement, budget identity verification, and the Linux secrets library. Run the design's access-control and credential tests.
3. Publish and test the fixed Linux launcher with Codex. Verify process isolation, cancellation, and pagination, then document the tested setup.
