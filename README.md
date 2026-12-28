<p align="center"><img src="icons/Preview.png" width="96" alt="SSHTunnel"></p>

# SSHTunnel · SSH 隧道助手

适用于 Windows 的 SSH 本地端口转发客户端。用一个托盘图标管理多条隧道，支持断线重连和首次连接时的图形化主机指纹确认。

**Windows 10 22H2 / 11 x64** · **免安装** · [MIT 许可证](LICENSE)

## 界面预览

主窗口可同时查看多条隧道的连接状态、本地端口和远端目标。下方日志记录每条隧道的连接过程。

![SSH 隧道助手主窗口，展示 Web 服务、开发数据库和监控面板的转发规则](docs/screenshots/main.png)

| 编辑隧道 | 首次连接时核对主机指纹 |
| :---: | :---: |
| ![编辑隧道，设置 SSH 主机、端口映射和断线重连](docs/screenshots/editor.png) | ![确认服务器身份，核对 SHA-256 指纹后再信任](docs/screenshots/trust.png) |

截图中的主机、账号、指纹和连接记录均为演示数据。实际连接时，请向服务器管理员核对指纹。

## 下载与使用

从 [GitHub Releases](https://github.com/salamiGeek/SSHTunnel/releases/latest) 下载名称含有 **Portable** 的 ZIP 和对应的 SHA-256 校验文件。GitHub 自动生成的 Source code 压缩包仅含源码。

1. 将整个 ZIP 解压到当前用户可写的目录，双击 `SSHTunnel.exe`。包内已包含 .NET 桌面运行时和 OpenSSH 客户端。
2. 点击「添加隧道」，填写 SSH 主机或已有别名、本地端口、远端目标和端口。可单独指定用户名、SSH 端口和私钥。
3. 保存后点击「启动」。首次连接时，通过可信渠道向服务器管理员核对 SHA-256 指纹，确认一致再选择「信任并连接」。
4. 使用业务客户端访问本地端口。关闭窗口后应用仍驻留托盘，右键托盘图标可退出。

例如，要访问仅在服务器回环地址上监听的 HTTP 服务，可设置以下规则。

| 字段 | 示例 |
| --- | --- |
| SSH 主机 | ssh.example.org |
| 用户名 | demo |
| SSH 端口 | 22 |
| 本地端口 | 8080 |
| 远端目标 | 127.0.0.1 |
| 远端端口 | 80 |

连接后访问 `http://127.0.0.1:8080/`。远端目标由 SSH 服务器访问。应用创建的本地转发仅监听 IPv4 回环地址。若使用 SSH 别名，请先检查该别名是否另有转发规则。

## 连接与安全

- 后台连接使用公钥认证。支持已有密钥或生成 RSA 3072 密钥对。加密私钥需先在兼容的 ssh-agent 中解锁。
- 网络断开后按 2、5、10、20、30、60 秒间隔重试，最长间隔为 60 秒。已知主机密钥变化时会阻止连接。
- 启动、停止按钮会同步更新该规则的启动自连。Windows 登录自启需单独勾选。
- 规则与日志在应用目录的 `Data` 下，可能包含服务器地址、用户名和私钥路径。密钥及主机信任记录在用户的 `.ssh` 目录中。**请勿公开这些目录、原始日志或带真实配置的截图。**
- 主程序未进行发行者代码签名。请核对下载来源和哈希值。升级前退出应用并备份自己的 Data 目录。

详见[绿色版使用说明](PORTABLE.txt)。

## 从源码构建

使用 Windows x64 和 PowerShell 7.6。首次构建需要联网。脚本校验固定版本的上游归档哈希，使用 PowerShell 附带的 Roslyn 编译，并将发行文件写入 `dist`。

```powershell
.\build.ps1
```

可选集成测试使用现有、已信任并可免交互登录的测试主机。请先退出其他绿色版实例，确保本机和远程的同号端口提供相同且响应稳定的 HTTP 根页面。测试通过临时本地端口验证转发、重连和退出清理。

```powershell
.\Verify.ps1 -AliasName test-host -RemotePort 8080
```

## 许可与依赖

本项目源代码及原创图标采用 [MIT](LICENSE) 许可。分发包使用 .NET 10.0.16 和 [Win32-OpenSSH 10.4.0.0p1-Preview](https://github.com/PowerShell/Win32-OpenSSH/releases/tag/10.4.0.0p1-Preview)。第三方组件各自适用其许可，相关文件随 ZIP 提供。
