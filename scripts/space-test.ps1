<#
Sets off the explosions in space, 50 km up, over an empty map, at midday, golden hour and just after twilight, from the same camera, and notes what is still drawn up there after each.
  -Film   instead films them from the ground just after twilight, at real speed, as film.mp4.
  -Time   instead times each part of the nuclear one, live, without pictures.
Takes about a minute. Pictures: BepInEx/EffectsPlusBenchmark/space test.
#>
param([switch]$Film, [switch]$Time)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$game = ([xml](Get-Content "$root\GameDir.local.targets")).Project.PropertyGroup.GameDir
if (Get-Process NuclearOption -ErrorAction SilentlyContinue) { throw 'Close the game first.' }
python "$root\Benchmark\make-space-mission.py"
$out = "$game\BepInEx\EffectsPlusBenchmark\space test"
New-Item -ItemType Directory $out -Force | Out-Null
Remove-Item "$out\*.png"
$process = Start-Process "$game\NuclearOption.exe" -ArgumentList (@('-epMission "Effects Plus Space Test"', "-epSpace `"$out`"") + $(if ($Film) { '-epFilm' }) + $(if ($Time) { '-epTime' })) -WorkingDirectory $game -PassThru
if (-not $process.WaitForExit(240000)) { $process.Kill(); throw 'The game did not finish in 4 minutes.' }
Select-String 'Space test|Nuke time|Warning:Effects Plus\]|Benchmark failed' "$game\BepInEx\LogOutput.log" | ForEach-Object { $_.Line }
if ($Time) { return }
if (-not (Get-ChildItem "$out\*.png")) { throw 'No pictures. See Player.log.' }
if ($Film) { ffmpeg -v error -y -framerate 60 -i "$out\film %04d.png" -vf scale=1280:-2 -c:v libx264 -crf 18 -pix_fmt yuv420p "$out\film.mp4" }
