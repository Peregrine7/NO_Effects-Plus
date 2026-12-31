<#
Runs the benchmark of Effects Plus: plays the recording of its mission with a fixed camera path, times every frame, and writes a table of results.
  -Record   plays the mission first, to record it anew (needed once, and after changes to the mission).
  -Paused   also stops at each stage to measure what each effect costs there (about a minute each).
  -Variants on, off (Effects Plus off), or a setting of the mod as Section|Key|Value. Each is run -Runs times, in turns.
Results: BepInEx/EffectsPlusBenchmark/<date>. Do not touch the computer meanwhile, and keep it plugged in.
#>
param([switch]$Record, [switch]$Paused, [string[]]$Variants = @('on', 'off'), [int]$Runs = 2, [string]$Pictures = '')
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$game = ([xml](Get-Content "$root\GameDir.local.targets")).Project.PropertyGroup.GameDir
if (Get-Process NuclearOption -ErrorAction SilentlyContinue) { throw 'Close the game first.' }
$name = 'Effects Plus Benchmark'

function Start-Game([string[]]$Arguments, [int]$Minutes) {
    $process = Start-Process "$game\NuclearOption.exe" -ArgumentList ($Arguments | ForEach-Object { if ($_ -match '[ |]') { "`"$_`"" } else { $_ } }) -WorkingDirectory $game -PassThru
    if (-not $process.WaitForExit($Minutes * 60000)) { $process.Kill(); throw "The game did not finish in $Minutes minutes." }
}

if ($Record) {
    $track = "$game\BepInEx\EffectsPlusBenchmark\track.csv"
    # Else a game that stops early would leave that of the last time.
    Remove-Item $track -ErrorAction SilentlyContinue
    Start-Game @('-epMission', $name, '-epSeconds', 303) 9
    if (-not (Test-Path $track) -or [double]((Get-Content $track -Tail 1) -split ',')[0] -lt 295) { throw 'The game stopped before the mission was over. See Player.log.' }
    Copy-Item $track "$root\Benchmark\obj\track.csv" -Force
    # The fights go another way each time, and the camera follows them.
    python "$root\Benchmark\make-camera.py" "$root\Benchmark\obj\track.csv"
    if ($LASTEXITCODE) { throw 'No camera path.' }
}
$camera = Get-Content "$root\Benchmark\camera.json" -Raw | ConvertFrom-Json
$demo = Get-ChildItem "$game\NuclearReplay\demos\*$name*.ncdemo" | Sort-Object LastWriteTime | Select-Object -Last 1
if (-not $demo) { throw 'There is no recording yet. Run with -Record.' }
# Next to the recording under this name, Nuclear Replay also uses it when the recording is opened without this script.
$shots = [IO.Path]::ChangeExtension($demo.FullName, '.shots.json')
Copy-Item "$root\Benchmark\camera.json" $shots -Force
$out = "$game\BepInEx\EffectsPlusBenchmark\$(Get-Date -Format 'yyyy-MM-dd HHmm')"
New-Item -ItemType Directory $out | Out-Null
$replay = @('-ncReplay', $demo.FullName, '-ncShots', $shots, '-ncNoHud', '-epBench', $out)
foreach ($run in 1..$Runs) {
    foreach ($variant in $Variants) {
        Write-Host "$variant, run $run"
        $more = if ($Pictures -and $run -eq 1) { @('-epPictures', $Pictures) } else { @() }
        $before = @(Get-ChildItem "$out\frames-*.csv").Count
        Start-Game ($replay + @('-epVariant', $variant, '-epRun', $run) + $more) 10
        if (@(Get-ChildItem "$out\frames-*.csv").Count -eq $before) { throw "The game stopped before the replay began. See Player.log." }
    }
}
if ($Paused) {
    Write-Host 'paused'
    Start-Game ($replay + @('-epVariant', 'on', '-epRun', 'paused', '-epPause', (($camera.stages | ForEach-Object { $_.pause }) -join ','))) 25
    # Its frames are those between pauses.
    Move-Item "$out\frames-on-paused.csv" "$out\between-pauses.csv"
}
python "$root\Benchmark\report.py" $out | Tee-Object "$out\results.md"
