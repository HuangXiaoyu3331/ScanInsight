# ScanInsight

用于 Windows 的六面扫无读照片分析客户端。按事件目录浏览多相机照片，为每件包裹选择一个无读原因和一张典型照片。支持筛选、复核和导出事件明细、照片明细及分类汇总。

## 构建

在 Windows x64 上安装 .NET SDK（已使用 9.0.302 构建）和 .NET Framework 4.8 Developer Pack。在项目根目录打开 PowerShell，执行以下命令。

```powershell
.\build.ps1
.\ScanInsight.exe
```

发布时只需复制生成的 `ScanInsight.exe`。运行环境为 Windows 10 或 11 x64，需 .NET Framework 4.8 或更高版本。

## 使用

拖入线路目录或单个事件目录，也可以按 Ctrl+L 输入路径。每个事件目录包含一组 JPG 或 JPEG 照片。在九宫格中点击 ☆ 选一张典型照片，点另一张的 ☆ 即可替换。每件包裹只选择一个无读原因，按 Enter 完成判定。可按需双击查看原图，左右键切换照片，上下键切换事件。

## 导出 PDF 报告

全部包裹完成标记后，点击顶部的“导出 PDF 报告”。报告统计始终覆盖整个已打开目录。未完成时可定位到首个待处理包裹。PDF 生成期间按 Esc 可取消。

精简报告默认每类最多展示 4 张典型照片。点击“选入报告”可标记优先展示的包裹，名额不足时按时间顺序均匀补足。导出前可调整排序、照片上限和分类说明。详细报告逐件展示原始文件名、标签与备注。随报告导出的 CSV 包含全部记录，单独点击“导出明细”则按当前筛选范围导出。

程序使用系统微软雅黑生成可检索的中文 PDF，不需要安装打印机或联网。报告包含真实照片，请妥善保管。

程序只读访问照片，分析记录保存在 `%LOCALAPPDATA%\ScanInsight`。更多操作见[使用说明](使用说明.txt)。真实面单照片、含现场照片的截图和业务导出结果不随代码分发。

## 项目资料

| 版本 | 资料 | 用途 |
| --- | --- | --- |
| V1.8 | [需求文档](doc/ScanInsight-需求文档.md) | 当前业务规则、操作流程、报表口径和验收用例 |
| V1.8 | [导出设置](doc/images/ScanInsight-1.8-settings.png)、[分类说明](doc/images/ScanInsight-1.8-editor.png) | 查看新版报告设置界面 |
| V1.7 | [导出设置](doc/images/ScanInsight-1.7-settings.png) | 对照历史界面 |
| V1.0 | [Word 需求稿](doc/archive/ScanInsight-PRD-v1.0.docx)、[PDF 需求稿](doc/archive/ScanInsight-PRD-v1.0.pdf) | 初始设计与验收范围，已替换现场路径和示例时间 |
| 早期原型 | [交互原型](doc/archive/ScanInsight-prototype.html) | 下载后用 Edge 或 Chrome 打开。内置示意图，可从本地选择照片目录 |

早期原型采用多张证据照片并要求逐张打开。V1.8 按包裹选择一个原因和一张典型照片，允许直接在九宫格完成判定。开发与验收以 V1.8 需求文档为准。
