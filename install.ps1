$ErrorActionPreference = 'Stop'
$target = Join-Path $env:LOCALAPPDATA 'hold-to-remind'
$exe = Join-Path $target 'hold-to-remind.exe'
if (-not [Environment]::Is64BitProcess) { throw '需要 64 位 Windows' }

# The speech engine and model come with this package. The model is split, because GitHub takes no files over 100 MB.
$engine = Join-Path $PSScriptRoot 'engine'
$engineFiles = 'tokens.txt', 'sherpa-onnx-c-api.dll', 'onnxruntime.dll'
$modelParts = 1..10 | ForEach-Object { 'model.int8.onnx.part{0:00}' -f $_ }
$modelHash = 'C71F0CE00BEC95B07744E116345E33D8CBBE08CEF896382CF907BF4B51A2CD51'
foreach ($name in $engineFiles + $modelParts) {
    if (-not (Test-Path -LiteralPath (Join-Path $engine $name))) { throw "安装包不完整，缺少 engine\$name" }
}
New-Item -ItemType Directory -Force -Path $target | Out-Null

# Build from the source beside this script, with the C# compiler that is part of Windows (.NET Framework 4)
$compiler = Join-Path ([Runtime.InteropServices.RuntimeEnvironment]::GetRuntimeDirectory()) 'csc.exe'
if (-not (Test-Path -LiteralPath $compiler)) { throw "找不到 Windows 自带的编译器：$compiler" }
$new = Join-Path $target 'new.exe'
$icon = Join-Path $PSScriptRoot 'app.ico'
$options = @(
    '/nologo', '/target:winexe', '/platform:x64', '/optimize+', '/codepage:65001', "/out:$new"
    '/reference:System.dll', '/reference:System.Drawing.dll', '/reference:System.Windows.Forms.dll'
    "/win32icon:$icon", "/resource:$icon,app.ico", "/win32manifest:$(Join-Path $PSScriptRoot 'app.manifest')"
)
$sources = 'Parser.cs', 'HoldKey.cs', 'Native.cs', 'Recorder.cs', 'Speech.cs', 'Listener.cs', 'App.cs' | ForEach-Object { Join-Path $PSScriptRoot $_ }
& $compiler $options $sources
if ($LASTEXITCODE -ne 0) { throw '生成程序失败，请把上面的内容发给作者' }

# Replace the version that is running, if any. Up to 0.4 this program was called voice-reminder.
$oldTarget = Join-Path $env:LOCALAPPDATA 'voice-reminder'
$oldExe = Join-Path $oldTarget 'voice-reminder.exe'
Get-Process -Name 'hold-to-remind', 'voice-reminder' -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq $exe -or $_.Path -eq $oldExe } | ForEach-Object {
    $_.Kill()
    $_.WaitForExit()
}
foreach ($folder in 'Programs', 'Startup') {
    Remove-Item -LiteralPath (Join-Path ([Environment]::GetFolderPath($folder)) '语音提醒.lnk') -ErrorAction SilentlyContinue
}
if (Test-Path -LiteralPath $oldTarget) {
    # Take over the reminders, the chosen key and the model
    foreach ($name in 'reminders.txt', 'hold-key.txt', 'model.int8.onnx') {
        $from = Join-Path $oldTarget $name
        $to = Join-Path $target $name
        if ((Test-Path -LiteralPath $from) -and -not (Test-Path -LiteralPath $to)) { Move-Item -LiteralPath $from -Destination $to }
    }
    foreach ($name in 'voice-reminder.exe', 'new.exe', 'model.int8.onnx', 'tokens.txt', 'sherpa-onnx-c-api.dll', 'onnxruntime.dll', 'reminders.txt.tmp', 'key.txt', 'hotkey.txt', 'error.log') {
        Remove-Item -LiteralPath (Join-Path $oldTarget $name) -ErrorAction SilentlyContinue
    }
    # Only when nothing is left in it
    if (-not (Get-ChildItem -LiteralPath $oldTarget -Force)) { Remove-Item -LiteralPath $oldTarget -ErrorAction SilentlyContinue }
}
foreach ($name in $engineFiles) { Copy-Item -LiteralPath (Join-Path $engine $name) -Destination $target -Force }
$model = Join-Path $target 'model.int8.onnx'
if (-not (Test-Path -LiteralPath $model) -or (Get-FileHash -LiteralPath $model).Hash -ne $modelHash) {
    Write-Host '正在安装语音模型（约 240 MB）...'
    $output = [IO.File]::Create($model)
    try {
        foreach ($name in $modelParts) {
            $part = [IO.File]::OpenRead((Join-Path $engine $name))
            try { $part.CopyTo($output) } finally { $part.Dispose() }
        }
    } finally { $output.Dispose() }
    if ((Get-FileHash -LiteralPath $model).Hash -ne $modelHash) { throw '语音模型已损坏，请重新下载安装包' }
}
Move-Item -LiteralPath $new -Destination $exe -Force

# Start menu, and start with Windows (current user only)
$shell = New-Object -ComObject WScript.Shell
foreach ($place in @{ Folder = 'Programs'; Arguments = '' }, @{ Folder = 'Startup'; Arguments = '--background' }) {
    $shortcut = $shell.CreateShortcut((Join-Path ([Environment]::GetFolderPath($place.Folder)) '松手记.lnk'))
    $shortcut.TargetPath = $exe
    $shortcut.Arguments = $place.Arguments
    $shortcut.Save()
}
Start-Process -FilePath $exe -ArgumentList '--background'

Write-Host '安装完成：按住键盘左侧的 Alt 说“明天下午三点开会”，说完松开就会自动保存'
