<p align="center"><img src="assets/netconfiger-brand.png" width="96" alt="NetConfiger"></p>

# NetConfiger Desktop MCP

**ChatGPT 网页直控本地 Windows 开发环境，无需单独启动 Codex。**

NetConfiger Desktop MCP 是针对 OpenAI Tunnel Client 的独立开源 Windows 客户端，让 ChatGPT 网页端通过用户自行授权的 MCP 隧道直接操作本地开发环境。

[Windows x64 下载](https://github.com/my1039/NetConfiger-Desktop-MCP/releases) · [English](README.md) · [官网](https://netconfiger.com) · [自研引擎开发分支](https://github.com/my1039/NetConfiger-Desktop-MCP/tree/feature/native-mcp-engine)

## 核心价值
- 在 ChatGPT 网页端直接开发本地项目，读写文件、执行终端命令、编译、测试及 Git 操作。
- 无需启动 Codex 客户端或单独建立 Codex 会话；ChatGPT 与 MCP 的实际使用额度、权限及费用仍遵循 OpenAI 套餐和计费规则。
- 开发环境保留在自己的电脑，授权工具调用可能将所选数据及执行结果传给 ChatGPT。
- Windows 图形界面、单实例、系统托盘、后台守护及可选 SOCKS5 代理。
- 本地操作授权、审计与 Windows 当前用户 DPAPI 凭据加密。

## 版本与下载

| 版本 | 下载及源码 | 执行引擎 |
| --- | --- | --- |
| v1.0.0-preview | [Windows x64 安装包](https://github.com/my1039/NetConfiger-Desktop-MCP/releases/tag/v1.0.0-preview) | 旧版集成引擎 |
| 1.1.0 开发版 | [自研引擎源码](https://github.com/my1039/NetConfiger-Desktop-MCP/tree/feature/native-mcp-engine) | NetConfiger 自研 C# MCP 引擎 |

新版自主执行引擎已实现 15 项 MCP 工具及 C# 原生 SOCKS5 桥接，通过隔离功能测试、MCP 握手及本地模拟代理测试，并已在本地生成 Windows 独立安装包。新版运行不再依赖 Desktop Commander、Node.js 或 npm。

**1.1.0 尚未正式发布。** 真实隧道联调、升级及新装验收仍需完成。当前 Releases 提供的是旧版 1.0.0 预览安装包，仍包含其原有第三方运行依赖，不能与自研版混淆。

## 使用方式
1. 从 Releases 下载 Windows x64 安装包并核对 SHA-256。
2. 通过 [OpenAI 隧道上游项目](https://github.com/openai/tunnel-client) 获取自己的有效 Tunnel ID 和连接凭据。
3. 打开客户端，配置隧道凭据及可选代理，再启动连接。
4. 在支持 MCP 连接的 ChatGPT 环境中配置对应连接。
5. 默认保留逐次本地授权，不要将凭据或私人日志上传到 GitHub。

安装包未进行数字签名。仅本地健康状态正常不代表远程认证成功。

## 技术架构
ChatGPT 网页端 ↔ OpenAI Tunnel Client ↔ 本地 MCP 执行引擎 ↔ Windows 文件、终端及开发工具。

NetConfiger 管理连接、凭据、代理、后台监督及本地授权；新版自研引擎采用 C# 实现。

## 开源与安全
[当前主分支构建说明](docs/BUILD.md) · [自研引擎技术说明](https://github.com/my1039/NetConfiger-Desktop-MCP/blob/feature/native-mcp-engine/docs/NATIVE-ENGINE.md) · [安全说明](SECURITY.md) · [第三方版权声明](third-party/README.md)

项目采用 Apache-2.0 许可证。旧版及当前主分支保留 Desktop Commander（MIT）、Node.js 和 OpenAI 隧道组件的相关声明；自研分支保留 MCP SDK、.NET 等适用的许可证。本项目不是 OpenAI 官方产品。

官网：https://netconfiger.com
