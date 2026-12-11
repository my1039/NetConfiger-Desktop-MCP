# NetConfiger Desktop MCP

[Windows x64 安装包 / Releases](https://github.com/my1039/NetConfiger-Desktop-MCP/releases)

**直接使用 ChatGPT 网页端开发本地项目，无需启动 Codex。**

NetConfiger Desktop MCP 是针对 OpenAI Secure MCP Tunnel（OpenAI Tunnel Client）与 Desktop Commander MCP 的独立 Windows 图形化客户端。通过用户自行授权的连接，ChatGPT 网页端可以直接读取和编辑本地项目、执行终端命令、构建及测试。

## 为什么使用它？
- 在 ChatGPT 网页端进行编程和项目开发，源码和开发环境保留在自己的电脑。
- 不依赖 Codex 客户端或 Codex 会话，提供独立的网页端 MCP 开发工作流。
- 该工作流不要求单独启动 Codex 会话；ChatGPT 和 MCP 的实际用量、额度及费用仍以 OpenAI 当前套餐、权限和计费规则为准，不承诺无限量或免费使用。

[English](README.md) | [官网](https://netconfiger.com) | [构建说明](docs/BUILD.md)

## 功能
- 单实例管理窗口、系统托盘、重复启动唤醒。
- Tunnel ID、连接凭据设置，Windows 当前用户 DPAPI 加密。
- 直连、HTTP/HTTPS 和 SOCKS5 出站连接。
- 后台监督、可选自启动、健康检测及日志。
- 默认逐次确认命令，允许用户自行选择更宽泛的授权；全允许意味着远程请求可能操作本机文件和程序。

## 使用方式
Windows x64。用户须自行取得有效隧道账号、Tunnel ID 和运行凭据。安装后进入连接设置填写信息，再启动连接。不要将凭据、个人日志或授权设置上传至 GitHub。

## 项目状态
目前为预览版。GUI 单实例及托盘已实测；全新安装、卸载和切换凭据后的真实重连仍需验收。安装包不内置私人凭据。

本项目是独立第三方项目，并非 OpenAI 或 Desktop Commander 官方产品。保留各上游许可证及声明。
