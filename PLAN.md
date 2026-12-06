# Implementation plan

Implement the [initial design](DESIGN.md) in three milestones.

1. **Complete.** Stdio host, Refit client, and tool contracts verified end to end against the in-memory backend.
2. **Complete.** Profile enforcement, per-call budget verification, and libsecret lookup tested with a synthetic API and a private GNOME keyring.
3. **Complete.** Published the Linux x64 server and verified the fixed launcher with Codex, process isolation, cancellation, and pagination in a disposable guest. [Tested setup](CONFIGURATION.md)
