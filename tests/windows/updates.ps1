# On real Windows: an old copy of Sliver has to update itself from GitHub.
# Builds this code as version 1.0, starts it, and waits for the newest release to take its place.
$ErrorActionPreference = 'Stop'
$repo = Resolve-Path "$PSScriptRoot/../.."
$work = Join-Path ([IO.Path]::GetTempPath()) "sliver-$(Get-Random)"
New-Item -ItemType Directory $work, "$work/run" | Out-Null
Copy-Item "$repo/src", "$repo/assets", "$repo/build.cmd" $work -Recurse
$code = [IO.File]::ReadAllText("$work/src/Sliver.cs") -replace 'AssemblyVersion\("[0-9.]*"\)', 'AssemblyVersion("1.0.0.0")'
[IO.File]::WriteAllText("$work/src/Sliver.cs", $code)
& cmd /c "$work\build.cmd" | Out-Null
Copy-Item "$work/build/Sliver.new.exe" "$work/run/Sliver.exe"
Set-Content "$work/run/Sliver.ini" "[monitor]`nscreen = auto`n[workspace]`nname = Test`napp: Notepad = notepad | Alt+1 | #A6E3A1"   # so it doesn't open its settings
$latest = (Invoke-WebRequest "https://github.com/TallTeezSteez/sliver/releases/latest" -Method Head).BaseResponse.RequestMessage.RequestUri.Segments[-1].TrimStart('v')
Start-Process "$work/run/Sliver.exe"
$log = "$work/run/Sliver.log"; $ok = $false
for ($i = 0; $i -lt 30 -and -not $ok; $i++) { Start-Sleep 3; $ok = (Test-Path $log) -and ((Get-Content $log -Raw) -match "Got version $([regex]::Escape($latest)) from GitHub") -and ((Get-Content $log -Raw) -match "Started $([regex]::Escape($latest))\.") }
Get-Content $log
Get-Process Sliver -ErrorAction SilentlyContinue | Stop-Process -Force
if (-not $ok) { throw "It didn't update itself to $latest" }
Write-Host "Updated itself from 1.0 to $latest"
