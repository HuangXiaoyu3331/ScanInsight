param([string]$OutputFile='ScanInsight.exe')
$ErrorActionPreference='Stop'
Set-Location $PSScriptRoot
$version=(dotnet --version)
$csc=Join-Path (Split-Path (Get-Command dotnet).Source) "sdk\$version\Roslyn\bincore\csc.dll"
$refs="${env:ProgramFiles(x86)}\Reference Assemblies\Microsoft\Framework\.NETFramework\v4.8"
$libs='mscorlib','System','System.Core','System.Windows.Forms','System.Drawing','System.Web.Extensions','PresentationCore','WindowsBase','System.Xaml','System.Xml','Microsoft.VisualBasic'
$libargs=$libs | ForEach-Object {"/reference:$refs\$_.dll"}
dotnet $csc /nologo /nostdlib /target:winexe /platform:x64 /optimize+ /utf8output /win32manifest:app.manifest /win32icon:ScanInsight.ico "/out:$OutputFile" $libargs Model.cs Client.cs Report.cs ReportOptions.cs Check.cs
if($LASTEXITCODE){throw "Build failed"}
