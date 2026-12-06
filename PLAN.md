# Implementation plan

Implement the [initial design](DESIGN.md) in three milestones.

1. **Complete.** Stdio host, Refit client, and tool contracts verified end to end against the in-memory backend.
2. **Complete.** Profile enforcement, per-call budget verification, and libsecret lookup tested with a synthetic API and a private GNOME keyring.
3. Publish and test the fixed Linux launcher with Codex. Verify process isolation, cancellation, and pagination, then document the tested setup.
