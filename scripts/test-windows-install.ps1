# Smoke-test a fresh, non-admin install and removal inside the runner's temp folder.
param([Parameter(Mandatory = $true)][string]$Directory)
$ErrorActionPreference = 'Stop'
$setup = Get-Item (Join-Path $Directory '*-setup.exe')
$zip = Get-Item (Join-Path $Directory '*-win-*.zip')
if ($setup.Count -ne 1 -or $zip.Count -ne 1) { throw "Expected one Windows installer and archive" }

$work = Join-Path ([IO.Path]::GetTempPath()) ('ars-' + [guid]::NewGuid())
$install = Join-Path $work 'Installed App'
$portable = Join-Path $work 'portable'
Expand-Archive -LiteralPath $zip.FullName -DestinationPath $portable
$expected = Join-Path $portable $zip.BaseName

function Invoke-CheckedProgram([string]$File, [string]$Arguments) {
    $p = Start-Process -FilePath $File -ArgumentList $Arguments -PassThru
    if (-not $p.WaitForExit(120000)) {
        $p.Kill()
        throw "Timeout waiting for $File"
    }
    if ($p.ExitCode -ne 0) { throw "$File ended with exit code $($p.ExitCode)" }
}

$quiet = '/VERYSILENT /SUPPRESSMSGBOXES /NORESTART'
try {
    Invoke-CheckedProgram $setup.FullName "$quiet /DIR=""$install"" /LOG=""$work\setup.log"""
    if (Select-String -LiteralPath "$work\setup.log" -SimpleMatch 'VB-CABLE setup result' -Quiet) {
        throw 'Silent installation attempted to install a driver'
    }
    $uninstall = Join-Path $install 'unins000.exe'
    if (-not (Test-Path $uninstall)) { throw "Missing uninstaller" }
    foreach ($file in Get-ChildItem -Recurse -File $expected) {
        $name = [IO.Path]::GetRelativePath($expected, $file.FullName)
        $actual = Get-FileHash -LiteralPath (Join-Path $install $name)
        if ($actual.Hash -ne (Get-FileHash -LiteralPath $file.FullName).Hash) {
            throw "Installed file differs from portable archive: $name"
        }
    }
    $program = Join-Path $install 'AudioRelaySharp.exe'
    $versionFile = Join-Path $work 'version.txt'
    $version = Start-Process -FilePath $program -ArgumentList '--version' -PassThru -RedirectStandardOutput $versionFile
    if (-not $version.WaitForExit(30000)) { $version.Kill(); throw 'Version check timed out' }
    $version.WaitForExit()
    $info = Get-Content -Raw $versionFile
    $pattern = if ($zip.BaseName.EndsWith('-compatible')) { 'Compatible.*NativeAOT 10\.' } else { 'NativeAOT 11\.' }
    if ($version.ExitCode -ne 0 -or $info -notmatch $pattern) { throw "Unexpected desktop edition: $info" }
    Write-Host $info
    if (Test-Path -LiteralPath (Join-Path $install 'VBCABLE_Driver_Pack46.zip')) {
        # Verify the NativeAOT ZIP reader, runtime digest and setup file without requesting elevation.
        Invoke-CheckedProgram $program '--check-vb-cable'
    }
    Invoke-CheckedProgram (Join-Path $expected 'AudioRelaySharp.exe') '--check-opus'
    Invoke-CheckedProgram $program '--check-opus'
    Invoke-CheckedProgram $program '--check-local'
    Invoke-CheckedProgram $program '--check-rtc'
    Write-Host 'Verified installed files, native audio loopback and WebRTC configuration.'
    Invoke-CheckedProgram $uninstall "$quiet /LOG=""$work\uninstall.log"""
    if (Test-Path $program) { throw "Executable still present after uninstall" }
    Write-Host 'Uninstall succeeded.'
} catch {
    if (Test-Path "$work\setup.log") { Get-Content "$work\setup.log" -Tail 18 }
    throw
} finally {
    Remove-Item -LiteralPath $work -Recurse -Force -ErrorAction SilentlyContinue
}
