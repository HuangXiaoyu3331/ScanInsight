# ScanInsight

用于 Windows 的六面扫无读照片分析客户端。按事件目录浏览多相机照片，逐张查看原图、标记证据并记录人工判读结果。支持筛选、复核和导出事件明细、照片明细及分类汇总。

## 构建

在 Windows x64 上安装 .NET SDK（已使用 9.0.302 构建）和 .NET Framework 4.8 Developer Pack。在项目根目录打开 PowerShell，执行以下命令。

```powershell
.\build.ps1
.\ScanInsight.exe
```

发布时只需复制生成的 `ScanInsight.exe`。运行环境为 Windows 10 或 11 x64，需 .NET Framework 4.8 或更高版本。

## 使用

拖入线路目录或单个事件目录，也可以按 Ctrl+L 输入路径。每个事件目录包含一组 JPG 或 JPEG 照片。双击查看原图，左右键切换照片，上下键切换事件，Enter 完成判定。

程序只读访问照片，分析记录保存在 `%LOCALAPPDATA%\ScanInsight`。更多操作见[使用说明](使用说明.txt)。示例照片、现场截图和导出结果不随代码分发。
