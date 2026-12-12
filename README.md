<p align="center"><img src="assets/netconfiger-brand.png" width="96" alt="NetConfiger"></p>

# NetConfiger Desktop MCP

**Develop on your local Windows PC directly from ChatGPT Web — no separate Codex session required.**

[Windows x64 downloads / Releases](https://github.com/my1039/NetConfiger-Desktop-MCP/releases) · [中文文档](README.zh-CN.md) · [Website](https://netconfiger.com) · [Build](docs/BUILD.md) · [Security](SECURITY.md)

This development branch introduces the independent NetConfiger C# MCP execution engine for OpenAI Tunnel Client. It does not require Desktop Commander, Node.js, or npm at runtime. The existing preview on the main branch is not replaced by this development branch.

## Why use it?
- Develop in ChatGPT Web while files, terminal commands, builds and tests execute on your own authorized Windows PC.
- Native Windows connection manager, tray controls, native C# background supervisor and SOCKS5 proxy bridge (Windows Job Object process-tree ownership).
- Built-in MCP file and terminal tools with local approval and operation audit.
- No separate Codex session is required; ChatGPT and MCP usage remain subject to the applicable plan, limits, permissions and billing.

## Getting started
Windows x64 and your own supported OpenAI tunnel account, Tunnel ID and runtime key are required. Obtain credentials through the [upstream tunnel project](https://github.com/openai/tunnel-client). Use an independently verified installer or build from source. Enter your own credentials, select an optional proxy, and start the connection. Keep per-call approval enabled unless you explicitly trust every caller.

## Native engine
The engine implements fifteen MCP tools covering text and binary reads, atomic writes, exact block editing, directory operations, bounded search, PowerShell/CMD commands, incremental output, session interaction and management. The authenticated SOCKS5 bridge is also implemented in C#. See [native engine notes](docs/NATIVE-ENGINE.md) for test evidence and current limits.

## Architecture
ChatGPT Web ↔ OpenAI Tunnel Client ↔ NetConfiger MCP engine (C#).
NetConfiger Desktop MCP manages the connection, local approval, system tray, proxy and supervisor.

## Status
Native development preview. Isolated tests cover MCP handshake, tool discovery, core operations, approval and authenticated loopback SOCKS5 relay. Real tunnel interoperability, clean-machine installation and upgrade acceptance remain release gates. This is an independent project, not an official OpenAI product.

## License
Apache-2.0; see [third-party notices](third-party/README.md). The OpenAI tunnel runtime, official MCP C# SDK, .NET runtime and other NuGet dependencies retain their respective licenses and notices.
