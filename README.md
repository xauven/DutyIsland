# DutyIsland · 班级值日灵动岛

一款轻量的班级值日管理工具。把今日值日安排、实时天气、倒计日和时间，安静地放在屏幕顶部 —— 不打扰，却永远看得见。

- 🌐 **官网**：[zr.xauven.top](https://zr.xauven.top/)
- ⬇️ **下载**：官网 [下载页](https://zr.xauven.top/#download) · GitHub [Releases](https://github.com/xauven/DutyIsland/releases/latest)

## 功能特性

- **顶部灵动岛**：屏幕中上方的窄半透明信息条，横向展示日期、值日项、天气与时间；鼠标悬停自动降低不透明度，鼠标穿透不影响下方操作
- **智能轮换**：支持每日、每周、按「周次 + 星期」三种轮换模式，可跳过周末，也支持手动指定某天的值日生
- **真实天气**：按 IP 粗略自动定位获取实时天气，每 30 分钟刷新，断网显示缓存；也可手动填写城市
- **倒计日**：自定义标题与日期，天数直接显示在灵动岛上
- **定时提醒**：到点右下角弹出值日提醒卡片，带弹性动画，自动关闭
- **今日详情**：值日生 + 任务分配 + 明日预览
- **在线更新**：检查 → 下载 → 校验 → 安装全程可视化进度，更新后自动重启
- **首次向导**：首次打开引导完成基本设置；单实例运行，禁止多开

## 界面预览

![DutyIsland 顶部灵动岛](website/assets/island.png)

## 下载

| 版本 | 适用系统 | 说明 |
| --- | --- | --- |
| .NET 8 版 · 安装包 | Windows 10 1809 / 11 | 中文安装向导，一键安装、创建快捷方式、可卸载 |
| .NET 8 版 · 便携版 | Windows 10 1809 / 11 | 解压即用，不写系统，可放 U 盘 |
| .NET Framework 4.8 版 | Windows 7 SP1 及以上 | 兼容版，需先安装 .NET Framework 4.8 |

**安装包版**双击运行安装程序，按中文向导完成安装即可；**便携版**请完整解压整个压缩包到一个文件夹，再运行 `DutyIsland.exe`。首次打开会有使用向导。

## 从源码编译

需要 .NET SDK 8.0（[下载地址](https://dotnet.microsoft.com/download)）。

```bash
cd DutyIsland
dotnet publish DutyIsland.csproj -c Release -o publish
# 产物在 publish/ 目录，完整拷贝该文件夹即可运行
```

Windows 7 兼容版在 `DutyIsland.Win7/`，目标框架为 .NET Framework 4.8：

```bash
cd DutyIsland.Win7
dotnet publish DutyIsland.csproj -c Release -o publish
```

> 发布前若程序正在运行，请先结束 `DutyIsland.exe` 进程，否则 exe 被占用会导致复制失败。

## 项目结构

```
.
├── DutyIsland/         # 主程序（.NET 8 + WPF）
├── DutyIsland.Win7/    # Windows 7 兼容版（.NET Framework 4.8）
├── site/               # 更新中心后台（PHP 8.2，单入口 + JSON 文件存储）
├── website/            # 官网源码（静态页面 + 动态版本接口）
└── README.md
```

## 配置

配置保存在 `%AppData%/DutyIsland/config.json`，包含班级名称、值日生名单、任务、轮换规则、主题、天气、倒计日和提醒设置。设置窗口内修改会实时自动保存。

更新中心的后台数据（版本列表、管理员密码哈希、更新包）存放在服务器端 `data/` 和 `files/` 目录，已通过 `.gitignore` 排除，不会提交到本仓库。

## License

仅供学习与班级内部使用。
