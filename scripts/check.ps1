#Requires -Version 5.1
<#
.SYNOPSIS
    Build and test AnalyzerII on Windows with one command (P00.03, P00.04).
.DESCRIPTION
    Runs the same checks as CI: native configure/build/CTest, Rust fmt/Clippy/tests,
    the managed smoke test and the WPF desktop build. Enters the Visual Studio developer
    environment automatically when cl.exe is not on PATH and restores the caller's
    environment afterwards. Every selected step runs; the exit code is 1 if any failed.

    Reports (see docs/DEVELOPMENT.md, "Artifacts and reports") are written to
    artifacts/check/: one <step>.log per step, ctest-junit.xml and summary.json.
    The directory is cleared at the start of each run.
.EXAMPLE
    .\scripts\check.ps1
.EXAMPLE
    .\scripts\check.ps1 -Configuration Debug -Only native,managed
.EXAMPLE
    .\scripts\check.ps1 -Clean
#>
[CmdletBinding()]
param(
    [ValidateSet('native', 'rust', 'managed', 'desktop')]
    [string[]]$Only = @('native', 'rust', 'managed', 'desktop'),
    [ValidateSet('Release', 'Debug')]
    [string]$Configuration = 'Release',
    [switch]$Clean
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$reportDir = Join-Path $root 'artifacts\check'
$preset = if ($Configuration -eq 'Release') { 'default' } else { 'debug' }
$nativeDir = if ($Configuration -eq 'Release') { 'build\native' } else { 'build\native-debug' }
$results = New-Object System.Collections.Generic.List[object]
$toolchain = [ordered]@{}
$utf8 = New-Object System.Text.UTF8Encoding($false)
$started = [DateTime]::UtcNow
$savedEnv = @{}
Get-ChildItem Env: | ForEach-Object { $savedEnv[$_.Name] = $_.Value }

# Windows PowerShell wraps redirected native stderr as ErrorRecords; print it as plain text.
function ConvertTo-PlainText {
    process { if ($_ -is [System.Management.Automation.ErrorRecord]) { $_.Exception.Message } else { "$_" } }
}

function Enter-DevShell {
    if (Get-Command cl.exe -ErrorAction SilentlyContinue) { return }
    $vswhere = Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio\Installer\vswhere.exe'
    if (-not (Test-Path $vswhere)) { throw 'vswhere.exe not found; install Visual Studio with Desktop development with C++.' }
    $vs = & $vswhere -latest -products * -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath
    if (-not $vs) { throw 'No Visual Studio installation with the x64 C++ toolset was found.' }
    Import-Module (Join-Path $vs 'Common7\Tools\Microsoft.VisualStudio.DevShell.dll')
    Enter-VsDevShell -VsInstallPath $vs -SkipAutomaticLocation -DevCmdArguments '-arch=x64 -host_arch=x64' | Out-Null
}

function Add-ToolVersion([string]$Name, [scriptblock]$Query) {
    $ErrorActionPreference = 'Continue'
    try { $v = (& $Query 2>&1 | ConvertTo-PlainText | Select-Object -First 1 | Out-String).Trim() } catch { $v = '' }
    if (-not $v) { $v = 'not found' }
    $toolchain[$Name] = $v
    Write-Host ('{0,-8} {1}' -f $Name, $v)
}

function Invoke-Step([string]$Name, [scriptblock]$Command) {
    Write-Host "==> $Name" -ForegroundColor Cyan
    $log = ($Name -replace '[^a-z0-9]+', '-').Trim('-') + '.log'
    $lines = New-Object System.Collections.Generic.List[string]
    $sw = [Diagnostics.Stopwatch]::StartNew()
    $ErrorActionPreference = 'Continue'
    $global:LASTEXITCODE = 0
    try {
        & $Command 2>&1 | ConvertTo-PlainText | ForEach-Object { $lines.Add($_); Write-Host $_ }
        $code = $LASTEXITCODE
    }
    catch {
        $lines.Add("$_"); Write-Host $_ -ForegroundColor Red; $code = 1
    }
    $sw.Stop()
    [IO.File]::WriteAllLines((Join-Path $reportDir $log), $lines, $utf8)
    $stepResult = 'fail'
    if ($code -eq 0) { $stepResult = 'pass' }
    $results.Add([pscustomobject][ordered]@{
            name      = $Name
            result    = $stepResult
            exit_code = $code
            seconds   = [math]::Round($sw.Elapsed.TotalSeconds, 2)
            log       = $log
        })
}

Push-Location $root
try {
    if (Test-Path $reportDir) { Remove-Item -Recurse -Force $reportDir }
    New-Item -ItemType Directory -Force $reportDir | Out-Null
    if ($Only -contains 'native') { Enter-DevShell }

    Write-Host "==> Toolchain ($Configuration)" -ForegroundColor Cyan
    if ($Only -contains 'native') {
        Add-ToolVersion 'cmake' { cmake --version }
        Add-ToolVersion 'ninja' { ninja --version }
        Add-ToolVersion 'cl' { cl.exe }
        if ($env:WindowsSDKVersion) { $toolchain['winsdk'] = $env:WindowsSDKVersion.TrimEnd('\'); Write-Host ('{0,-8} {1}' -f 'winsdk', $toolchain['winsdk']) }
    }
    Add-ToolVersion 'rustc' { rustc --version }
    Add-ToolVersion 'cargo' { cargo --version }
    Add-ToolVersion 'dotnet' { dotnet --version }

    if ($Only -contains 'native') {
        if ($Clean -and (Test-Path $nativeDir)) { Remove-Item -Recurse -Force $nativeDir }
        $junit = Join-Path $reportDir 'ctest-junit.xml'
        Invoke-Step 'native: configure' { cmake --preset $preset }
        Invoke-Step 'native: build' { cmake --build --preset $preset }
        Invoke-Step 'native: ctest' { ctest --preset $preset --output-junit $junit }
    }
    if ($Only -contains 'rust') {
        Invoke-Step 'rust: fmt' { cargo fmt --all -- --check }
        Invoke-Step 'rust: clippy' { cargo clippy --workspace --all-targets --locked -- -D warnings }
        Invoke-Step 'rust: test' { cargo test --workspace --locked }
    }
    if ($Only -contains 'managed') {
        Invoke-Step 'managed: smoke' { dotnet run --project tests/managed/AnalyzerII.Smoke.csproj -c $Configuration }
    }
    if ($Only -contains 'desktop') {
        Invoke-Step 'desktop: build' { dotnet build desktop/AnalyzerII.Desktop/AnalyzerII.Desktop.csproj -c $Configuration }
    }

    $failedCount = @($results | Where-Object { $_.result -ne 'pass' }).Count
    try {
        $ErrorActionPreference = 'Continue'
        $commit = (git rev-parse HEAD 2>$null | Out-String).Trim()
        if (-not $commit) { $commit = $null }
        $dirty = [bool](git status --porcelain 2>$null | Out-String).Trim()
        $overall = 'pass'
        if ($failedCount -gt 0) { $overall = 'fail' }
        $ErrorActionPreference = 'Stop'
        $summary = [ordered]@{}
        $summary['schema'] = 'analyzerii.check-summary.v1'
        $summary['started_utc'] = $started.ToString('o')
        $summary['finished_utc'] = [DateTime]::UtcNow.ToString('o')
        $summary['platform'] = 'windows'
        $summary['os'] = [Environment]::OSVersion.VersionString
        $summary['configuration'] = $Configuration
        $summary['commit'] = $commit
        $summary['dirty'] = $dirty
        $summary['toolchain'] = $toolchain
        $summary['result'] = $overall
        $summary['steps'] = $results.ToArray()
        [IO.File]::WriteAllText((Join-Path $reportDir 'summary.json'), ($summary | ConvertTo-Json -Depth 5), $utf8)
    }
    catch {
        Write-Host "Could not write summary.json: $_" -ForegroundColor Red
        $failedCount++
    }
}
finally {
    Pop-Location
    foreach ($name in @(Get-ChildItem Env: | ForEach-Object Name)) {
        if (-not $savedEnv.ContainsKey($name)) { Remove-Item "Env:$name" -ErrorAction SilentlyContinue }
    }
    foreach ($entry in $savedEnv.GetEnumerator()) { Set-Item "Env:$($entry.Key)" $entry.Value }
}

Write-Host ''
$results | Format-Table name, result, exit_code, seconds -AutoSize | Out-String | Write-Host
Write-Host "Reports: $reportDir"
if ($failedCount -gt 0) {
    Write-Host "$failedCount step(s) failed." -ForegroundColor Red
    exit 1
}
Write-Host 'All checks passed.' -ForegroundColor Green
exit 0