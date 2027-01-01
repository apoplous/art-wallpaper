# Installs the app as a user would, on the runner's own desktop, and checks what it does.
$ErrorActionPreference = 'Stop'
$app = "$env:LOCALAPPDATA\Kadraki"; $run = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run'
New-Item -ItemType Directory -Force dist/check | Out-Null
$script:failed = 0
function Check($name, $ok, $more = '') { if ($ok) { "OK app $name $more" } else { "FAIL app $name $more"; $script:failed++ } }
function Settings { Get-Content "$app\settings.json" -Raw -Encoding UTF8 | ConvertFrom-Json }
function Put($s) { ($s | ConvertTo-Json -Depth 6) -replace '"/Date\((-?\d+)\)/"', '"\/Date($1)\/"' | Set-Content "$app\settings.json" -Encoding UTF8 }
function Wait($test) { foreach ($i in 1..60) { try { if (& $test) { return $true } } catch { }; Start-Sleep 2 }; return $false }
function Bat($file) { # waits for the script only, not for the app it starts
  $p = Start-Process cmd -ArgumentList "/c $file < nul > dist\check\$file.txt 2>&1" -PassThru -WindowStyle Hidden
  if (-not $p.WaitForExit(120000)) { "FAIL app $file did not finish"; $script:failed++ }
  Get-Content "dist\check\$file.txt" }
function Install { Bat 'install.bat' }
function Stop-App { Get-Process Kadraki -ErrorAction SilentlyContinue | Stop-Process -Force; Start-Sleep 2 }

Install
Check 'first painting' (Wait { (Settings).Current.Id }) (Settings).Current.Title
Check 'autostart after a first installation' ((Get-ItemProperty $run).Kadraki)
$wall = (Get-ItemProperty 'HKCU:\Control Panel\Desktop').Wallpaper
Check 'wallpaper is set' ($wall -eq (Settings).CurrentFile) $wall
Copy-Item $wall dist/check/first.jpg

# a room, the evening and Greek, chosen while the app is closed; then an upgrade with autostart switched off
Stop-App
$s = Settings; $s.Room = 'greek'; $s.Language = 'el'; $s.LastChangeUtc = '/Date(0)/'; $first = $s.Current.Id
Put $s
Remove-ItemProperty $run -Name Kadraki
Install
Check 'painting by a Greek painter' (Wait { (Settings).Current.Id -like 'greek:*' -and (Settings).Current.Id -ne $first }) (Settings).Current.Title
Check 'autostart stays off after an upgrade' (-not (Get-ItemProperty $run).Kadraki)
Copy-Item (Settings).CurrentFile dist/check/greek.jpg

# only the caption changes: same painting, drawn again
Stop-App
$s = Settings; $s.Caption = $false; $id = $s.Current.Id; $file = $s.CurrentFile
$s.LastChangeUtc = '/Date(' + [DateTimeOffset]::UtcNow.ToUnixTimeMilliseconds() + ')/'
Put $s
Start-Process "$app\Kadraki.exe"
Check 'caption change redraws the same painting' ((Wait { (Settings).CurrentFile -ne $file }) -and (Settings).Current.Id -eq $id)
Check 'cache keeps only the current picture' ((Get-ChildItem "$app\cache").Count -le 3) (Get-ChildItem "$app\cache").Count

# only works suitable for everyone, with a room chosen that later versions no longer have
Stop-App
$s = Settings; $s.Room = 's'; $s.ForEveryone = $true; $s.LastChangeUtc = '/Date(0)/'; $before = $s.Current.Id
Put $s
Start-Process "$app\Kadraki.exe"
Check 'painting suitable for everyone' (Wait { (Settings).Current.Id -ne $before }) (Settings).Current.Id
$key = ((Settings).Current.Id -split ':', 2)[1]
$line = (Select-String -Path src/Data.cs -SimpleMatch $key -Encoding utf8 | Select-Object -First 1).Line.Trim()
Check 'a removed room falls back to everything' ((Settings).Room -eq '')
Check 'it is one of the chosen works' ($line -match '\|[msfwqplcn]+",$' -or ((Settings).Current.Id -like 'greek:*' -and $line -notmatch 'x",$')) $line

# a damaged settings file: the copy is used
Stop-App
Set-Content "$app\settings.json" '{"Minutes":'
Start-Process "$app\Kadraki.exe"; Start-Sleep 6; Stop-App
$log = if (Test-Path "$app\errors.log") { Get-Content "$app\errors.log" -Raw } else { '' }
Start-Process "$app\Kadraki.exe"; Start-Sleep 8
Check 'settings recovered from the copy' ((Wait { (Settings).ForEveryone }))
Check 'still running' ([bool](Get-Process Kadraki -ErrorAction SilentlyContinue))
Stop-App
"errors.log:"; $log
Bat 'uninstall.bat'
Check 'uninstall.bat removes everything' (-not (Test-Path $app))
exit $script:failed
