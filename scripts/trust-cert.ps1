$ErrorActionPreference = "Stop"

$repoRoot = Resolve-Path (Join-Path $PSScriptRoot "..")
$cerPath = Join-Path $repoRoot "certs\KeyvizNative.cer"
$distDir = Join-Path $repoRoot "dist"
$distExe = Join-Path $distDir "Keyviz.exe"

if (-not (Test-Path $cerPath)) {
    throw "Public certificate not found at: $cerPath. Run scripts\sign-release.ps1 first."
}

Write-Host "1/3 Importing $cerPath into Cert:\CurrentUser\Root (Windows will ask for confirmation)..." -ForegroundColor Cyan
Import-Certificate -FilePath $cerPath -CertStoreLocation Cert:\CurrentUser\Root | Format-List Thumbprint, Subject, NotAfter

Write-Host "2/3 Importing $cerPath into Cert:\CurrentUser\TrustedPublisher..." -ForegroundColor Cyan
Import-Certificate -FilePath $cerPath -CertStoreLocation Cert:\CurrentUser\TrustedPublisher | Format-List Thumbprint, Subject, NotAfter

if (Test-Path $distDir) {
    Write-Host "3/3 Unblocking files in $distDir ..." -ForegroundColor Cyan
    Get-ChildItem $distDir -File | Unblock-File -ErrorAction SilentlyContinue
}

if (Test-Path $distExe) {
    Write-Host "`n--- Verifying signature on dist\Keyviz.exe ---" -ForegroundColor Green
    $sig = Get-AuthenticodeSignature $distExe
    [PSCustomObject]@{
        Path          = $sig.Path
        Status        = $sig.Status
        StatusMessage = $sig.StatusMessage
        Subject       = $sig.SignerCertificate.Subject
        Thumbprint    = $sig.SignerCertificate.Thumbprint
    } | Format-List
}

Write-Host "Done. Future launches of Keyviz.exe should no longer show the unknown publisher warning." -ForegroundColor Green
