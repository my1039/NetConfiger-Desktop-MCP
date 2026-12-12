# Native engine migration — 1.1.0 development branch

## Scope
NetConfiger.Mcp is an independently implemented C# MCP tool server using the official MCP SDK for the protocol. It also supplies an authenticated loopback HTTP CONNECT-to-SOCKS5 bridge. The upstream OpenAI tunnel runtime is unchanged. The previous preview stays on main and is not automatically upgraded.

## Tools
read_file, read_bytes, write_file, edit_block, list_directory, get_file_info, create_directory, move_file, search_files, start_process, read_process_output, interact_with_process, list_sessions, force_terminate, release_session.

The tool schema is deliberately not a byte-for-byte clone of the previous service. File reads and edits are bounded; text edits assume text encoding supported by the reader; search is bounded by depth, file count, size and duration. Terminal sessions use redirected streams, not a full ConPTY terminal. Sessions are in memory, capped at 32 and not recovered across an engine restart. Only engine-managed sessions can be stopped by force_terminate. Long-lived descendant cleanup and more complex interactive console applications require additional lifecycle tests.

## Security
Default local manual approval remains mandatory unless the user has explicitly configured temporary or broad authorization. Missing or invalid policy fails closed. Authorized actions require a writable audit log. Audit records identify tool/outcome, not argument contents. Control-plane and bridge secrets are removed from the environment before launching tools. This is not an OS sandbox: approved operations run with the current user's rights. The approval policy and settings paths are retained for upgrade compatibility. No personal configurations or test authorization values are bundled.

## Validation and release gates
- Local C# compilation and self-contained win-x64 publication.
- Isolated test harness covers policy, file I/O, exact edit, search, session input/output, stop and audit.
- Real stdio handshake and discovery of 15 tool schemas.
- Loopback-only SOCKS5 fixture checks proxy authentication, upstream username/password negotiation, remote DNS target and data relay.
- Still required: actual OpenAI tunnel and ChatGPT connection test, real approval UI interaction, session cleanup under abrupt shutdown, upgrade/rollback, clean installer/uninstaller, broader security review and performance comparison. Do not label the migration stable before these pass.

## Native supervisor and startup recovery
The persistent PowerShell supervisor is removed. SupervisorHost.exe directly owns the tunnel and proxy process tree using Windows Job Objects; every runtime attempt has its own child job, and the host lifetime job prevents orphan descendants on abrupt termination. Startup configuration failures are reported through an atomic state snapshot; the GUI checks PID, creation time and executable identity instead of assuming Task Scheduler state is authoritative. A named stop event coordinates controlled stop/restart. The GUI uses the Windows Task Scheduler COM API. The installer registers only an opt-in logon trigger, not a recurring minute watchdog.

Verified on Windows in an isolated fixture: missing credentials, port conflict, invalid proxy, startup and local health, duplicate prevention, graceful stop, abrupt host death, runtime crash recovery, real temporary Task Scheduler launch and task stop. The production tunnel and production scheduled task are not touched by these tests. A state-file replacement race found in repeated tests was fixed with bounded retry and shared-delete reads.

For a legacy installation with orphaned background processes, the local migration helper in scripts/migrate-legacy.ps1 switches to a separately staged native directory only after explicit desktop confirmation. It backs up task XML, preserves credentials and the old directory, checks process identity and ownership, and attempts task rollback if native local startup fails. Real tunnel reconnection and the full migration/rollback path still require acceptance on the actual installation.