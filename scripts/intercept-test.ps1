<#
Plays "Effects Plus Space Intercepts" by itself: real launchers of ballistic missiles, and the game's own air defence against them, with nothing steered by the benchmark plugin.
  -Hands   with the controls and the camera free, until the game is closed.
Lists every launch and every end of a missile. Pictures of the explosions in space: BepInEx/EffectsPlusBenchmark/intercept*.png.
#>
param([int]$Seconds = 330, [switch]$Hands)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$game = ([xml](Get-Content "$root\GameDir.local.targets")).Project.PropertyGroup.GameDir
if (Get-Process NuclearOption -ErrorAction SilentlyContinue) { throw 'Close the game first.' }
python "$root\Benchmark\make-intercept-mission.py"
$out = "$game\BepInEx\EffectsPlusBenchmark"
Remove-Item "$out\intercept *.png"
$process = Start-Process "$game\NuclearOption.exe" -ArgumentList (@('-epMission "Effects Plus Space Intercepts"') + $(if ($Hands) { '-epNatural', '-epHands' } else { '-epNatural', "-epSeconds $Seconds" })) -WorkingDirectory $game -PassThru
if ($Hands) { $process.WaitForExit() }
elseif (-not $process.WaitForExit(($Seconds + 90) * 1000)) { $process.Kill(); throw 'The game did not finish in time.' }
# The heights are right from the next run on, also when it is played by hand.
Copy-Item "$out\heights.json" "$root\Benchmark\heights-intercepts.json"
python "$root\Benchmark\make-intercept-mission.py"
Select-String 'Watch:|Load errors|Warning:Effects Plus\]|Benchmark failed|Mission played' "$game\BepInEx\LogOutput.log" | ForEach-Object { $_.Line }
