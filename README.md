![MailIsland](https://raw.githubusercontent.com/ywydog/MailIsland/an/docs/assets/banner.png)

# MailIsland

MailIsland 是一个为 [ClassIsland](https://github.com/ClassIsland/ClassIsland) 制作的邮箱插件，把国内常用邮箱的收件、发件和新邮件提醒带进课表工具。

> 稳住，接住，你的每封邮件。

## 功能

- 多邮箱账号管理，支持 IMAP / SMTP 与授权码登录
- 收件箱、发件箱、HTML 正文渲染与附件下载
- 支持表格、内嵌图片、常见行内样式，并可在系统浏览器中查看完整排版
- 正文、主题和发件人可框选复制，也可一键复制整段正文
- 新邮件提醒：关键词、免打扰、通讯组过滤、合并提醒
- 提醒渠道：ClassIsland 提醒、插件消息窗口、Windows 系统通知，可同时启用多个
- 通讯组：按组维护收件人，供提醒和指令库复用
- 指令库：按邮件主题匹配指令，按顺序执行发送邮件、截图等行动
- 消息窗口：居中逐封显示新邮件，支持类型识别、语音播报和附件下载
- 调试页：连接测试、接收验证、本地投递与通讯组/指令检查

## 环境要求

- ClassIsland 2.2（插件 API 2.2）
- Windows 10 1809 及以上
- 邮箱已开启 IMAP / SMTP 并使用授权码（非登录密码）

## 构建

```bash
dotnet build MailIsland.sln -c Debug
```

插件工程目标框架为 `net10.0-windows10.0.17763.0`。在非 Windows 环境进行编译检查时，可使用：

```bash
dotnet build MailIsland.sln -c Debug -p:CreateCipx=false
```

## 相关链接

- [MailIsland 仓库](https://github.com/ywydog/MailIsland)
- [SystemTools](https://github.com/Programmer-MrWang/SystemTools)
- [Thunderbird for Android](https://github.com/thunderbird/thunderbird-android)

## 作者

- ywydog

## 许可证

本项目使用 GNU General Public License v3.0，详见 [LICENSE](LICENSE)。

温馨提示：本插件为社区制作，使用 AI 辅助开发，请在测试后再确认是否投入生产环境。
