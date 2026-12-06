# OneDrive 清理工具

[![Build](https://github.com/HhhhhhhS/OneDriveCleaner/actions/workflows/build.yml/badge.svg)](https://github.com/HhhhhhhS/OneDriveCleaner/actions/workflows/build.yml)
[![License: MIT](https://img.shields.io/badge/License-MIT-blue.svg)](LICENSE)

基于 [WPF-UI](https://github.com/lepoco/wpfui)（WinUI 3 风格）的 OneDrive 卸载工具。
一键卸载 Microsoft OneDrive，并阻止其自动启动与自动重装；支持深色模式、Mica 云母背景与系统主题色跟随。

![界面预览](docs/preview.png)

## 功能

- **一键卸载并禁用**：停止进程 → 卸载 OneDrive → 删除自动更新计划任务与服务 → 重启资源管理器释放外壳扩展 → 删除残留目录 → 清理注册表与侧栏入口 → 禁用系统安装器 → 设置组策略
- **状态检测**：安装目录/版本、进程、自动更新任务、更新服务、系统安装器、自启动与侧栏、组策略、残留目录
- **恢复 OneDrive**：需要二次确认，仅在主动要求时使用
- **防止自动重装**：删除更新任务/服务、禁用 `OneDriveSetup.exe`
- **运行日志**：实时彩色日志，记录每一步结果
- **界面**：WPF-UI 4.x、Mica 云母背景、跟随系统深浅色与强调色、更纱黑体（缺失时自动回退）
- **便携**：单文件 exe，自带 .NET 运行时，无需安装

## 系统要求

- Windows 10 / 11（x64）
- 需要管理员权限（卸载与组策略操作）
- 运行 exe 无需安装 .NET 运行时

## 下载与使用

1. 到 [Releases](https://github.com/HhhhhhhS/OneDriveCleaner/releases) 下载最新的 `OneDrive清理工具.exe`
2. 双击运行，在 UAC 提示中点「是」
3. 点击「一键卸载并禁用」，等待日志显示「清理完成」

首次打开时会在 exe 同目录自动创建 `onedrive-backup` 文件夹，用于存放备份的安装器与日志。

> 卸载不会删除你已同步到本机的文件。Windows 大版本功能更新或 `sfc`/DISM 修复后，
> 系统可能重新部署 `OneDriveSetup.exe`，届时再次运行本工具即可（可重复执行）。

## 从源码构建

需要 [.NET SDK 10.0](https://dotnet.microsoft.com/download)：

```powershell
git clone https://github.com/HhhhhhhS/OneDriveCleaner.git
cd OneDriveCleaner
dotnet build src/OneDriveCleaner/OneDriveCleaner.csproj -c Release

dotnet publish src/OneDriveCleaner/OneDriveCleaner.csproj `
  -c Release -r win-x64 --self-contained true `
  -p:PublishSingleFile=true `
  -p:IncludeNativeLibrariesForSelfExtract=true `
  -p:EnableCompressionInSingleFile=true `
  -o release
```

发布后将 `release/OneDriveCleaner.exe` 重命名为 `OneDrive清理工具.exe` 即可。

## 项目结构

```
OneDriveCleaner/
├── .github/workflows/build.yml   # GitHub Actions 构建
├── docs/preview.png              # 界面截图
├── src/OneDriveCleaner/
│   ├── OneDriveCleaner.csproj    # 项目文件（WPF-UI、单文件发布配置）
│   ├── app.manifest              # 管理员权限清单
│   ├── App.xaml(.cs)             # 应用入口、主题跟随、首次创建备份目录
│   ├── MainWindow.xaml(.cs)      # 主界面与交互
│   ├── Services/OneDriveService.cs  # 状态检测、清理、恢复逻辑
│   └── icon.ico                  # 应用图标
├── LICENSE
└── README.md
```

## 说明

- 更纱黑体（Sarasa UI SC）为可选字体：未安装时自动回退到微软雅黑。
- 备份与日志位置：`<exe 目录>/onedrive-backup`。

## 许可

[MIT](LICENSE)
