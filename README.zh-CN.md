# NetConfiger Desktop MCP

面向 Windows 的独立 MCP 桌面管理客户端，通过用户自行授权的 OpenAI 隧道连接本地 MCP 服务。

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
