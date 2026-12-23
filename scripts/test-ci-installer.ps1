param(
    [Parameter(Mandatory)][string]$InstallerPath
)

$ErrorActionPreference = 'Stop'
if ($env:RUNNER_ENVIRONMENT -ne 'github-hosted') {
    throw 'Run this installation test on a disposable GitHub-hosted Windows runner.'
}

$installer = (Resolve-Path -LiteralPath $InstallerPath).Path
$testRoot = Join-Path $env:RUNNER_TEMP ("keyviz-install-test-" + [guid]::NewGuid())
$appDir = Join-Path $testRoot 'app'
New-Item -ItemType Directory -Path $testRoot | Out-Null

function Invoke-TestSetup([string]$Phase) {
    $log = Join-Path $testRoot "$Phase.log"
    $setup = Start-Process -FilePath $installer -ArgumentList @(
        '/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART', '/NOICONS',
        ('/DIR="{0}"' -f $appDir), ('/LOG="{0}"' -f $log)
    ) -Wait -PassThru
    if ($setup.ExitCode -ne 0) {
        if (Test-Path -LiteralPath $log) { Get-Content -LiteralPath $log -Tail 40 }
        throw "Setup during $Phase exited with code $($setup.ExitCode)."
    }
    return $log
}

Invoke-TestSetup -Phase 'fresh' | Out-Null
$app = Start-Process -FilePath (Join-Path $appDir 'Keyviz.exe') -WorkingDirectory $appDir -PassThru
try {
    $mutex = $null
    for ($attempt = 0; $attempt -lt 50; $attempt++) {
        if ([Threading.Mutex]::TryOpenExisting('Keyviz_Native_SingleInstance_Mutex', [ref]$mutex)) {
            $mutex.Dispose()
            break
        }
        if ($app.HasExited) { throw 'Keyviz exited during startup.' }
        Start-Sleep -Milliseconds 100
    }
    if (!$mutex) { throw 'The installed Keyviz did not start.' }

    # Startup creates the mutex before registering the IPC command handler.
    Start-Sleep -Seconds 1
    if ($app.HasExited) { throw 'The installed copy is not running before the upgrade.' }

    $upgradeLog = Invoke-TestSetup -Phase 'upgrade'
    if (!$app.HasExited -or $app.ExitCode -ne 0 -or
        !(Select-String -LiteralPath $upgradeLog -SimpleMatch 'Keyviz exited before the installer replaced files.' -Quiet)) {
        throw 'Setup did not wait for a graceful Keyviz exit before replacing files.'
    }
    Write-Output 'Fresh install and upgrade with a running Keyviz both passed.'
}
finally {
    if (!$app.HasExited) {
        & (Join-Path $appDir 'Keyviz.exe') --quit
    }
    $app.Dispose()
}
