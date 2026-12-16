# Builds everything into .\dist
#   dist\plugin\ETS2-ATS-NowPlayingHUD.dll   in-game plugin (also embedded in the app)
#   dist\app\ETS2-ATS-NowPlayingHUD.exe      resident app (tray); installs the plugin and builds the HUD mod
#                                            from the tray menu (or: install.bat)
# Needs: zig (winget install zig.zig), .NET 10 SDK
$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot

$zig = (Get-Command zig -ErrorAction SilentlyContinue).Source
if (-not $zig) { $zig = Join-Path $env:LOCALAPPDATA 'Microsoft\WinGet\Links\zig.exe' }
if (-not (Test-Path $zig)) { throw 'zig not found (winget install zig.zig)' }

New-Item -ItemType Directory -Force dist\plugin, build | Out-Null
$libs = '-ld3d11', '-ldxgi', '-ldxguid', '-luuid'
& $zig cc -target x86_64-windows-gnu -O2 -shared -o dist\plugin\ETS2-ATS-NowPlayingHUD.dll native\nowplaying_hud.c @libs
if ($LASTEXITCODE) { throw 'plugin build failed' }
Remove-Item dist\plugin\*.pdb, dist\plugin\*.lib -ErrorAction SilentlyContinue
# offline test harness: build\nph_test.exe <plugin.dll> <seconds> <out.bmp>
& $zig cc -target x86_64-windows-gnu -O1 -o build\nph_test.exe native\test\nph_test.c @libs
if ($LASTEXITCODE) { throw 'test harness build failed' }

# the app embeds dist\plugin\ETS2-ATS-NowPlayingHUD.dll, so it is built after the plugin
dotnet publish app\ETS2-ATS-NowPlayingHUD -c Release -o dist\app
if ($LASTEXITCODE) { throw 'app build failed' }
Write-Host 'done: dist\plugin, dist\app'
