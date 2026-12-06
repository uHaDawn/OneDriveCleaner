# OneDrive 清理工具

基于 WPF-UI 的 OneDrive 卸载工具，采用 WinUI 3 风格界面，支持深色模式和 Mica 背景。

![界面预览](docs/preview.png)

## 功能

- 卸载 Microsoft OneDrive
- 停止 OneDrive 进程，删除更新任务和更新服务
- 禁用系统安装器 OneDriveSetup.exe，防止系统更新重装
- 检测安装目录、版本、进程、任务、服务、组策略等状态
- 支持恢复 OneDrive，需二次确认
- 首次启动自动创建 onedrive-backup 备份目录

## 系统要求

- Windows 10 或 Windows 11，64 位
- 需要管理员权限

## 下载与使用

1. 从 Releases 下载 OneDriveCleaner.exe
2. 双击运行，在 UAC 提示中选择允许
3. 点击一键卸载并禁用按钮，等待日志显示清理完成

卸载不会删除已同步到本机的文件。如果系统更新后 OneDrive 重新出现，再次运行本工具即可。

## 从源码构建

需要 .NET SDK 10.0。

```powershell
git clone https://github.com/uHaDawn/OneDriveCleaner.git
cd OneDriveCleaner
dotnet publish src/OneDriveCleaner/OneDriveCleaner.csproj `
  -c Release -r win-x64 --self-contained true `
  -p:PublishSingleFile=true `
  -p:IncludeNativeLibrariesForSelfExtract=true `
  -p:EnableCompressionInSingleFile=true `
  -o release
```

发布产物为 release/OneDriveCleaner.exe。

## 项目结构

```
OneDriveCleaner/
├── .github/workflows/build.yml
├── docs/preview.png
├── src/OneDriveCleaner/
│   ├── OneDriveCleaner.csproj
│   ├── app.manifest
│   ├── App.xaml
│   ├── App.xaml.cs
│   ├── MainWindow.xaml
│   ├── MainWindow.xaml.cs
│   ├── Services/OneDriveService.cs
│   └── icon.ico
├── .gitignore
├── LICENSE
└── README.md
```

## 许可

MIT
