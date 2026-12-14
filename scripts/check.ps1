#Requires -Version 5.1
<#
.SYNOPSIS
    Build and test AnalyzerII on Windows with one command (P00.03).
.DESCRIPTION
    Runs the same checks as CI: native configure/build/CTest, Rust fmt/Clippy/tests,
    the managed smoke test and the WPF desktop build. Enters the Visual Studio developer
    environment automatically when cl.exe is not on PATH and restores the caller's
    environment afterwards. Every selected step runs; the exit code is 1 if any failed.
.EXAMPLE
    .\scripts\check.ps1
.EXAMPLE
    .\scripts\check.ps1 -Only rust,managed
.EXAMPLE
    .\scripts\check.ps1 -Clean
#>
[CmdletBinding()]
param(
    [ValidateSet('native', 'rust', 'managed', 'desktop')]
    [string[]]$Only = @('native', 'rust', 'managed', 'desktop'),
    [switch]$Clean
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$results = New-Object System.Collections.Generic.List[object]
$savedEnv = @{}
Get-ChildItem Env: | ForEach-Object { $savedEnv[$_.Name] = $_.Value }

function Enter-DevShell {
    if (Get-Command cl.exe -ErrorAction SilentlyContinue) { return }
    $vswhere = Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio\Installer\vswhere.exe'
    if (-not (Test-Path $vswhere)) { throw 'vswhere.exe not found; install Visual Studio with Desktop development with C++.' }
    $vs = & $vswhere -latest -products * -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath
    if (-not $vs) { throw 'No Visual Studio installation with the x64 C++ toolset was found.' }
    Import-Module (Join-Path $vs 'Common7\Tools\Microsoft.VisualStudio.DevShell.dll')
    Enter-VsDevShell -VsInstallPath $vs -SkipAutomaticLocation -DevCmdArguments '-arch=x64 -host_arch=x64' | Out-Null
}

# Windows PowerShell wraps redirected native stderr as ErrorRecords; print it as plain text.
function ConvertTo-PlainText {
    process { if ($_ -is [System.Management.Automation.ErrorRecord]) { $_.Exception.Message } else { $_ } }
}

function Get-ToolVersion([string]$Name, [scriptblock]$Query) {
    $ErrorActionPreference = 'Continue'
    try { $v = (& $Query 2>&1 | ConvertTo-PlainText | Select-Object -First 1 | Out-String).Trim() } catch { $v = 'not found' }
    if (-not $v) { $v = 'not found' }
    Write-Host ('{0,-8} {1}' -f $Name, $v)
}

function Invoke-Step([string]$Name, [scriptblock]$Command) {
    Write-Host "==> $Name" -ForegroundColor Cyan
    $sw = [Diagnostics.Stopwatch]::StartNew()
    $ErrorActionPreference = 'Continue'
    $global:LASTEXITCODE = 0
    try { & $Command 2>&1 | ConvertTo-PlainText | ForEach-Object { Write-Host $_ }; $code = $LASTEXITCODE } catch { Write-Host $_ -ForegroundColor Red; $code = 1 }
    $sw.Stop()
    $results.Add([pscustomobject]@{ Step = $Name; Result = $(if ($code -eq 0) { 'PASS' } else { "FAIL ($code)" }); Seconds = [math]::Round($sw.Elapsed.TotalSeconds, 1) })
}

Push-Location $root
try {
    if ($Only -contains 'native') { Enter-DevShell }

    Write-Host '==> Toolchain' -ForegroundColor Cyan
    if ($Only -contains 'native') {
        Get-ToolVersion 'cmake' { cmake --version }
        Get-ToolVersion 'ninja' { ninja --version }
        Get-ToolVersion 'cl' { cl.exe }
    }
    Get-ToolVersion 'rustc' { rustc --version }
    Get-ToolVersion 'cargo' { cargo --version }
    Get-ToolVersion 'dotnet' { dotnet --version }
    if ($env:WindowsSDKVersion) { Write-Host ('{0,-8} {1}' -f 'winsdk', $env:WindowsSDKVersion.TrimEnd('\')) }

    if ($Only -contains 'native') {
        if ($Clean -and (Test-Path build\native)) { Remove-Item -Recurse -Force build\native }
        Invoke-Step 'native: configure' { cmake --preset default }
        Invoke-Step 'native: build' { cmake --build --preset default }
        Invoke-Step 'native: ctest' { ctest --preset default }
    }
    if ($Only -contains 'rust') {
        Invoke-Step 'rust: fmt' { cargo fmt --all -- --check }
        Invoke-Step 'rust: clippy' { cargo clippy --workspace --all-targets --locked -- -D warnings }
        Invoke-Step 'rust: test' { cargo test --workspace --locked }
    }
    if ($Only -contains 'managed') {
        Invoke-Step 'managed: smoke' { dotnet run --project tests/managed/AnalyzerII.Smoke.csproj -c Release }
    }
    if ($Only -contains 'desktop') {
        Invoke-Step 'desktop: build' { dotnet build desktop/AnalyzerII.Desktop/AnalyzerII.Desktop.csproj -c Release }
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
$results | Format-Table -AutoSize | Out-String | Write-Host
$failed = @($results | Where-Object { $_.Result -ne 'PASS' }).Count
if ($failed -gt 0) {
    Write-Host "$failed step(s) failed." -ForegroundColor Red
    exit 1
}
Write-Host 'All checks passed.' -ForegroundColor Green
exit 0