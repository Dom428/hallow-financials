# Hallow Financials uninstaller (run from Windows Settings > Apps, or directly).
# It removes the app only. Your encrypted vault, its backups and your settings stay in %APPDATA%\HallowFinancials -
# delete that folder yourself if you're sure you don't need them any more.
$dest = Join-Path $env:LOCALAPPDATA 'Programs\Hallow Financials'
Add-Type -AssemblyName System.Windows.Forms
if ([System.Windows.Forms.MessageBox]::Show("Uninstall Hallow Financials?`n`nYour encrypted vault and its backups are kept (in %APPDATA%\HallowFinancials).", 'Uninstall Hallow Financials', 'YesNo', 'Question') -ne 'Yes') { return }
if (Get-Process HallowFinancials -ErrorAction SilentlyContinue) { try { & (Join-Path $dest "HallowFinancials.exe") --cmd quit | Out-Null; Start-Sleep -Milliseconds 1500 } catch { } }
Get-Process HallowFinancials -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue
Start-Sleep -Milliseconds 600
Remove-ItemProperty 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run' -Name 'HallowFinancials' -ErrorAction SilentlyContinue
foreach ($dir in [Environment]::GetFolderPath('Programs'), [Environment]::GetFolderPath('Desktop')) { Remove-Item (Join-Path $dir 'Hallow Financials.lnk') -ErrorAction SilentlyContinue }
Remove-Item 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\HallowFinancials' -Recurse -ErrorAction SilentlyContinue
Start-Process cmd.exe -ArgumentList "/c timeout /t 2 /nobreak >nul & rmdir /s /q `"$dest`"" -WindowStyle Hidden
[System.Windows.Forms.MessageBox]::Show("Hallow Financials is uninstalled.`n`nYour encrypted vault and backups are still in $env:APPDATA\HallowFinancials (reinstall to open them again).", 'Hallow Financials') | Out-Null
