param([string]$OutputFile = (Join-Path $PSScriptRoot '..\..\Jarvis-One-3.5-beta.exe'))
$ErrorActionPreference = 'Stop'
$compiler = Join-Path $env:windir 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$worker = Join-Path $PSScriptRoot '..\worker'
& $compiler /nologo /target:winexe /optimize+ /codepage:65001 "/lib:$env:windir\Microsoft.NET\Framework64\v4.0.30319\WPF" /r:UIAutomationClient.dll /r:UIAutomationTypes.dll /r:WindowsBase.dll /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Web.Extensions.dll /r:System.IO.Compression.dll "/resource:$PSScriptRoot\Desktop.zip,Desktop.zip" "/resource:$PSScriptRoot\check_desktop.py,check_desktop.py" "/resource:$worker\day_worker.py,day_worker.py" "/resource:$worker\services.py,services.py" "/resource:$worker\manager.py,manager.py" "/resource:$worker\screen.ps1,screen.ps1" "/resource:$worker\index.html,index.html" "/out:$OutputFile" (Join-Path $PSScriptRoot 'JarvisOne.cs') (Join-Path $PSScriptRoot 'PcSession.cs')
if ($LASTEXITCODE -ne 0) { throw 'Windows compilation failed' }
$ui = Start-Process -FilePath $OutputFile -WindowStyle Hidden -ArgumentList '--check-ui' -Wait -PassThru
if ($ui.ExitCode -ne 0) { throw "Interface smoke test failed $($ui.ExitCode)" }
Get-FileHash -LiteralPath $OutputFile