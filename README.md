# CodexLink

> **仅限个人非商业使用** · [查看完整许可](LICENSE)  
> Personal, non-commercial use only. Commercial use requires prior written permission.

个人学习和非商业兴趣项目可免费使用。公司业务、个人接单、收费服务和商业集成均需事先取得书面授权。欢迎分享本项目链接。

**Windows 上的 Codex 网络诊断与代理配置助手。** 当 Codex 反复显示 `Reconnecting…`，可以先看重试记录、检查本地代理端口，再决定是否调整线路。

[下载 Windows x64 便携版](https://github.com/Supspirit/CodexLink/releases/latest) · [使用说明与恢复办法](docs/usage.md) · [反馈问题](https://github.com/Supspirit/CodexLink/issues)

![CodexLink 主界面、重试记录和节点排名，使用模拟数据](docs/preview.png)

*图中测试结果、重试次数和节点排名均为演示数据。*

作者 [@Supspirit](https://github.com/Supspirit)。如果 CodexLink 帮到了你，欢迎到[项目主页](https://github.com/Supspirit/CodexLink)点一颗 Star。

## 能帮你解决什么问题

| 遇到的情况 | 从哪里开始 |
| --- | --- |
| 浏览器正常，Codex 频繁重连 | 打开「详细诊断 → 重试记录」，对比 30 分钟、1 小时和 24 小时的重试情况 |
| 代理软件改了端口 | 查看「高级设置」，核对进程及端口。出现修复提示时，确认后再保存 |
| 延迟很低，上传仍然很慢 | 用「节点优选」对比响应时间、波动和上传速度。工具只推荐，不自动切换全局节点 |
| 希望保留 Codex 原来的启动方式 | 开启「Codex 自动优化」，保存后完整退出并重开 Codex 一次。无需助手常驻 |

## 快速开始

1. 准备 Windows x64、.NET Framework 4.8、已运行过的 Codex 和可信的本机 HTTP 或混合代理。节点优选还需要可识别的 Clash Verge 订阅缓存及 Mihomo 内核。
2. 打开 [Releases](https://github.com/Supspirit/CodexLink/releases/latest)，在 **Assets** 中下载名称以 `-win-x64.zip` 结尾的附件。解压后运行 `CodexLink.exe`。程序尚未进行发布者代码签名。
3. 启动时仅检查本机。要测试服务及上传，可点击「一键诊断」。如果自动优化已开启且端口正确，无需重复设置。

## 配置和隐私

- 确认后，助手会更新 Codex 配置目录下的 `.env` 中与代理相关的四项变量。使用同一目录的 CLI 和继承变量的子进程也可能受影响。助手不接管快捷方式，不改系统代理。
- 一键诊断会向两个服务地址发出匿名请求，并向 Cloudflare 上传 1.5 MB 随机数据。节点优选最多对 4 条线路分别做上传测试。测试端点能看到出口 IP。
- 可在「高级设置」撤销最近一次变更。删除助手会保留已保存的代理配置。
- 提交 Issue 前请检查截图和报告，切勿公开 `.env`、密钥、订阅地址、原始日志或私人会话。

这是独立社区工具，与 OpenAI 无官方关联。它不提供代理服务。重试统计可帮助排查问题，无法单独确定断开方，也不能保证消除所有重连。

## 从源码构建

在 Windows x64 上安装 .NET SDK 8 或更高版本以及 .NET Framework 4.8。在仓库根目录打开 PowerShell，运行以下命令。

```powershell
.\build.ps1 -Test
```

输出文件位于 `artifacts\CodexLink.exe`。详见[构建、测试和故障恢复说明](docs/usage.md)。
