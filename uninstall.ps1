$target = Join-Path $env:LOCALAPPDATA 'hold-to-remind'
$exe = Join-Path $target 'hold-to-remind.exe'
Get-Process -Name 'hold-to-remind' -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq $exe } | ForEach-Object {
    $_.Kill()
    $_.WaitForExit()
}
foreach ($folder in 'Programs', 'Startup') {
    Remove-Item -LiteralPath (Join-Path ([Environment]::GetFolderPath($folder)) '松手记.lnk') -ErrorAction SilentlyContinue
}
foreach ($name in 'hold-to-remind.exe', 'new.exe', 'model.int8.onnx', 'tokens.txt', 'sherpa-onnx-c-api.dll', 'onnxruntime.dll', 'reminders.txt', 'reminders.txt.tmp', 'hold-key.txt', 'sounds.txt', 'error.log', 'LICENSE', 'NOTICE.md', 'uninstall.exe') {
    Remove-Item -LiteralPath (Join-Path $target $name) -ErrorAction SilentlyContinue
}
# Left by the one-file installer
Remove-Item -LiteralPath (Join-Path $target 'licenses') -Recurse -ErrorAction SilentlyContinue
Remove-Item -LiteralPath 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\hold-to-remind' -ErrorAction SilentlyContinue
Remove-Item -LiteralPath $target -ErrorAction SilentlyContinue
Write-Host '已卸载，保存的提醒也已删除'
