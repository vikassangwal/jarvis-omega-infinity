param([switch]$Live,[switch]$Hosted)
$ErrorActionPreference='Stop'
if ($Hosted -and ($env:GITHUB_ACTIONS -ne 'true' -or $env:RUNNER_ENVIRONMENT -ne 'github-hosted')) {
    throw 'Hosted checks must run on a GitHub-hosted runner'
}
if ($Hosted -and $Live) { throw 'Personal account sign-in is only for the local test' }
if ($Hosted -and ![Environment]::UserInteractive) {
    Write-Warning 'No interactive desktop on this runner. Mouse and keyboard test skipped.'
    return
}
$compiler=Join-Path $env:windir 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$refs=Join-Path $env:windir 'Microsoft.NET\Framework64\v4.0.30319\WPF'
$python=if (!$Hosted -and (Test-Path "$env:LOCALAPPDATA\Programs\Python\Python315\python.exe")) {
    "$env:LOCALAPPDATA\Programs\Python\Python315\python.exe"
} else { (Get-Command python -CommandType Application | Select-Object -First 1).Source }
$driver=if ($Live) { Join-Path $PSScriptRoot '..\worker\manager.py' } else { Join-Path $PSScriptRoot 'fixture_manager.py' }
$test=Join-Path ([IO.Path]::GetTempPath()) ('JarvisCheck-'+[guid]::NewGuid().ToString('N')+'.exe')
$editor=[IO.Path]::ChangeExtension($test,'editor.exe')
try {
    & $compiler /nologo /target:winexe /codepage:65001 /r:System.Windows.Forms.dll /r:System.Drawing.dll "/out:$editor" (Join-Path $PSScriptRoot 'PcEditor.cs')
    if ($LASTEXITCODE -ne 0) { throw 'Editor fixture build failed' }
    & $compiler /nologo /target:exe /codepage:65001 "/lib:$refs" /r:UIAutomationClient.dll /r:UIAutomationTypes.dll /r:WindowsBase.dll /r:System.Web.Extensions.dll /r:System.Windows.Forms.dll /r:System.Drawing.dll "/resource:$driver,manager.py" "/out:$test" (Join-Path $PSScriptRoot 'PcSession.cs') (Join-Path $PSScriptRoot 'PcCheck.cs')
    if ($LASTEXITCODE -ne 0) { throw 'Test build failed' }
    & $test $python guard
    if ($LASTEXITCODE -ne 0) { throw 'PC guard check failed' }
    $mode=if ($Live) {'run'} else {'watch'}
    & $test $python $mode $editor
    if ($LASTEXITCODE -ne 0) { throw 'PC control test failed' }
} finally {
    if (Test-Path -LiteralPath $editor) { Remove-Item -LiteralPath $editor }
    if (Test-Path -LiteralPath $test) { Remove-Item -LiteralPath $test }
}
