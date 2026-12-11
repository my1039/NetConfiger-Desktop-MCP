<p align="center"><img src="assets/netconfiger-brand.png" width="96" alt="NetConfiger"></p>

# NetConfiger Desktop MCP

[Windows x64 downloads / Releases](https://github.com/my1039/NetConfiger-Desktop-MCP/releases)

**Develop on your local Windows PC directly from ChatGPT in your web browser — without launching Codex.**

NetConfiger Desktop MCP is an independent Windows GUI for OpenAI Secure MCP Tunnel (OpenAI Tunnel Client) and Desktop Commander MCP. It connects an authorized local development environment to ChatGPT, allowing chat-based coding, file editing, terminal commands, builds and tests on your own computer.

## Why use it?
- Work from the ChatGPT web interface while code, project files and development tools remain on your computer.
- Use a browser-based MCP development workflow instead of launching a Codex session.
- No separate Codex session is required for this workflow. ChatGPT and MCP usage remain subject to the applicable OpenAI plan, limits, permissions and billing; unlimited or free usage is not guaranteed.

[中文文档](README.zh-CN.md) · [Website](https://netconfiger.com) · [Build](docs/BUILD.md) · [Security](SECURITY.md)

**Status: early preview.** GUI single-instance and tray behavior have been tested on Windows. Fresh installation, reconnect and uninstall acceptance testing remain pending.

## Features
- Native Windows GUI, single-instance activation and system tray controls.
- Tunnel ID and runtime key configuration using Windows current-user DPAPI.
- Direct, HTTP/HTTPS and SOCKS5 outbound connections (SOCKS5 via a local bridge).
- Background supervision, optional scheduled startup, local health and separate remote status.
- Per-call local approval by default; broad approval is optional and grants extensive access to the connected computer.

## Getting started
Requires Windows x64, your own supported tunnel account, Tunnel ID and runtime key. Obtain credentials through the [upstream tunnel project](https://github.com/openai/tunnel-client).
1. Build from source or obtain a verified installer from Releases when available.
2. Open connection settings and enter your own tunnel credentials.
3. Select an outbound proxy if needed and start the connection.
4. Keep local command approval enabled unless you explicitly trust all requests arriving through the tunnel.

Local health does not establish remote authentication. Never publish credentials or personal logs.

## Architecture
WinForms manager and tray → Windows scheduled task → SupervisorHost → PowerShell supervisor → tunnel runtime → local approval guard → Desktop Commander MCP.

## License and attribution
Apache-2.0 for the independently developed wrapper, subject to the rights of its contributors. The upstream OpenAI tunnel runtime and Desktop Commander remain separately licensed; see [third-party notices](third-party/README.md).
This is an independent project, not an official product of OpenAI or Desktop Commander. NetConfiger branding identifies this project; third-party names identify interoperability.

Website: https://netconfiger.com
