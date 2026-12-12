# NetConfiger Desktop MCP

**ChatGPT 网页直控本地 Windows 开发环境，无需单独启动 Codex。**

[Windows x64 下载](https://github.com/my1039/NetConfiger-Desktop-MCP/releases) · [English](README.md) · [官网](https://netconfiger.com) · [构建说明](docs/BUILD.md)

本开发分支采用 NetConfiger 自研 C# MCP 执行引擎，保留 OpenAI Tunnel Client，运行时不再依赖 Desktop Commander、Node.js 或 npm。现有公开预览版不受此开发分支影响。

## 核心功能
- 使用 ChatGPT 网页端读取、修改本地项目、执行命令、编译及测试。
- Windows 图形管理界面、单实例、托盘及原生 C# 后台监督（Windows Job Object 进程树管理）。
- 用户自行授权的隧道 ID 和连接凭据；Windows 当前用户 DPAPI 加密。
- 直连、HTTP/HTTPS 代理与 C# 原生 SOCKS5 桥接。
- 十五项自研 MCP 工具，覆盖文件、目录、搜索、终端会话与增量输出。
- 默认逐次授权及操作审计；宽泛授权意味着受信任的远程请求可以操作本机。

## 使用
Windows x64。用户须自行获得有效隧道账号、Tunnel ID 与凭据。安装后配置连接并启动。无需单独启动 Codex 会话，但 ChatGPT 和 MCP 的实际用量与费用遵循 OpenAI 套餐及计费规则。

## 开发状态
自主引擎已进行隔离测试。真实隧道联调、干净环境安装卸载、升级与全面兼容性测试仍属于发布前验收项目。详见 [自研引擎说明](docs/NATIVE-ENGINE.md)。

本项目为独立开源项目，并非 OpenAI 官方产品。保留第三方依赖的许可证及声明。
