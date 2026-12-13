param(
    [switch]$Launch
)
$ErrorActionPreference = "Stop"
$proj = Join-Path $PSScriptRoot "TaskbarQuotaBar.csproj"
$distDir = Join-Path $PSScriptRoot "dist"
$installDir = "$env:LOCALAPPDATA\Programs\TaskbarQuotaBar"
$exePath = Join-Path $installDir "TaskbarQuotaBar.exe"

# Prefer user-local dotnet SDK if present
$userDotnet = Join-Path $env:USERPROFILE ".dotnet\dotnet.exe"
$dotnetCmd = if (Test-Path $userDotnet) { $userDotnet } else { "dotnet" }

& $dotnetCmd build $proj -c Release --nologo
if ($LASTEXITCODE -ne 0) { throw "Build failed" }

$builtExe = Join-Path $PSScriptRoot "bin\Release\net48\TaskbarQuotaBar.exe"
if (!(Test-Path $builtExe)) { throw "Built exe not found: $builtExe" }

New-Item -ItemType Directory -Force -Path $distDir | Out-Null
$distExe = Join-Path $distDir "TaskbarQuotaBar.exe"
Copy-Item $builtExe $distExe -Force

# The version lives only in the project file; the built exe must carry it
$projVersion = ([xml](Get-Content $proj)).Project.PropertyGroup.Version | Where-Object { $_ } | Select-Object -First 1
$exeVersion = (Get-Item $distExe).VersionInfo.FileVersion
if (-not $exeVersion.StartsWith("$projVersion")) { throw "Version mismatch: project $projVersion, exe $exeVersion" }
if (git -C $PSScriptRoot tag --list "v$projVersion") { Write-Warning "Tag v$projVersion already exists: bump <Version> in the project file before releasing" }

$hash = (Get-FileHash -Path $distExe -Algorithm SHA256).Hash.ToLowerInvariant()
Set-Content -Path (Join-Path $distDir "TaskbarQuotaBar.exe.sha256") -Value "$hash  TaskbarQuotaBar.exe" -NoNewline

$sizeKb = [Math]::Round((Get-Item $distExe).Length / 1KB, 1)
Write-Host "Built single-file net48 exe: $distExe ($sizeKb KB)"
Write-Host "SHA256: $hash"

if ($Launch) {
    cmd /c "taskkill /IM TaskbarQuotaBar.exe /F >nul 2>&1"
    New-Item -ItemType Directory -Force -Path $installDir | Out-Null
    for ($i = 0; $i -lt 10; $i++) {
        try {
            Copy-Item $distExe $exePath -Force -ErrorAction Stop
            break
        } catch {
            if ($i -eq 9) { throw }
            Start-Sleep -Milliseconds 500
        }
    }
    # Launch on user's active interactive desktop via one-shot scheduled task
    $ErrorActionPreference = "Continue"
    $taskName = "TaskbarQuotaBar_LaunchOnce"
    cmd /c "schtasks /Delete /TN $taskName /F >nul 2>&1"
    cmd /c "schtasks /Create /TN $taskName /TR `"`"$exePath`"`" /SC ONCE /ST 23:59 /F /IT >nul 2>&1"
    cmd /c "schtasks /Run /TN $taskName >nul 2>&1"
    Start-Sleep -Seconds 2
    cmd /c "schtasks /Delete /TN $taskName /F >nul 2>&1"
    Write-Host "Updated and launched on interactive desktop: $exePath"
}
