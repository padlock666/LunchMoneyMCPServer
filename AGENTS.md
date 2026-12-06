# Project instructions

- Target Linux with C# and .NET 10. Use the official MCP C# SDK, Refit for Lunch Money API calls, and Shouldly for test assertions.
- Use local stdio for MCP. Reserve stdout for protocol messages and send sanitized diagnostics to stderr.
- Design the GNOME Keyring/libsecret integration independently using public documentation. Do not consult the owner's other implementations.
- Enforce account and field permissions on every tool call, including nested records and errors. The first release is read-only. Any future write needs explicit user authorization for the exact change.
- Use synthetic data and credentials in automated tests. Keep tokens and financial payloads out of logs.
- Keep all project documentation concise and current. Update or remove stale details when behavior or plans change. Give each fact one home and link to it elsewhere.
