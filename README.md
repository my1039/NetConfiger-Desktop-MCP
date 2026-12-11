<p align="center"><img src="assets/netconfiger-brand.png" width="96" alt="NetConfiger"></p>

# NetConfiger Desktop MCP

**Develop locally with ChatGPT Web — no separate Codex session required.**

An open-source Windows client for OpenAI Tunnel Client, enabling ChatGPT in your browser to work directly with your authorized local development environment.

[Download Windows x64](https://github.com/my1039/NetConfiger-Desktop-MCP/releases) · [中文文档](README.zh-CN.md) · [Official website](https://netconfiger.com) · [Native engine development](https://github.com/my1039/NetConfiger-Desktop-MCP/tree/feature/native-mcp-engine)

## Why NetConfiger?
- Use ChatGPT Web to read and edit local project files, run terminal commands, build software, test and perform Git operations on your Windows PC.
- No need to launch the Codex client or create a separate Codex session. ChatGPT and MCP usage remain subject to applicable OpenAI plan limits, permissions and billing.
- Your local development environment stays on your computer. Authorized tool calls can transmit selected data and results to ChatGPT.
- Native Windows GUI, system tray, single-instance management, background supervision and optional SOCKS5 proxy support.
- Local approval and audit controls; credentials encrypted at rest with Windows current-user DPAPI.

## Windows downloads and native engine

| Version | Availability | Execution engine |
| --- | --- | --- |
| v1.0.0-preview | [Windows x64 installer](https://github.com/my1039/NetConfiger-Desktop-MCP/releases/tag/v1.0.0-preview) | Legacy integration |
| 1.1.0 development | [Source and migration notes](https://github.com/my1039/NetConfiger-Desktop-MCP/tree/feature/native-mcp-engine) | Independent NetConfiger C# MCP engine |

The new native engine implements 15 local MCP tools and a C# SOCKS5 bridge. It has passed isolated core-operation, MCP handshake and loopback proxy tests. Its self-contained Windows installer has been built locally. It removes Desktop Commander, Node.js and npm as runtime dependencies. The native version has not yet been published as a Release; real tunnel interoperability, upgrade and clean-install acceptance remain release gates.

The downloadable 1.0.0 preview is the previous implementation. It still includes its original third-party runtime components; see the technical notices below. Do not confuse it with the native version.

## Getting started
1. Download the Windows x64 installer from Releases and verify its SHA-256 checksum.
2. Obtain your own supported OpenAI tunnel credentials through the [upstream tunnel project](https://github.com/openai/tunnel-client).
3. Open NetConfiger Desktop MCP, configure your Tunnel ID and connection credential, and select a proxy if needed.
4. Start the connection and configure the corresponding MCP connection in ChatGPT, where supported.
5. Keep per-call local approval enabled unless you explicitly trust the remote requests.

Never publish credentials or private logs. Local health alone does not prove remote authentication. The installer is unsigned.

## Architecture

ChatGPT Web ↔ OpenAI Tunnel Client ↔ local MCP execution engine ↔ Windows files, terminal and development tools.

NetConfiger manages the connection, credentials, proxy, supervision and local approvals. The native development branch supplies NetConfiger's independently implemented C# engine.

## Source, security and licensing

[Build the current main branch](docs/BUILD.md) · [Native engine architecture and test scope](https://github.com/my1039/NetConfiger-Desktop-MCP/blob/feature/native-mcp-engine/docs/NATIVE-ENGINE.md) · [Security](SECURITY.md) · [Third-party notices](third-party/README.md)

NetConfiger source is licensed under Apache-2.0. The 1.0.0 preview and main branch retain their original Desktop Commander (MIT), Node.js and OpenAI tunnel runtime notices. The native branch retains its applicable MCP SDK and .NET notices. This is an independent project, not an official OpenAI product.

Website: https://netconfiger.com
