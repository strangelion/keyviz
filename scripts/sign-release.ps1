param(
    [string]$Subject = "CN=Keyviz Native Local Dev",
    [string]$TimestampUrl = "http://timestamp.digicert.com"
)

$ErrorActionPreference = "Stop"

$repoRoot = Resolve-Path (Join-Path $PSScriptRoot "..")
$certsDir = Join-Path $repoRoot "certs"
$distDir = Join-Path $repoRoot "dist"
$publicCer = Join-Path $certsDir "KeyvizNative.cer"
$projectPath = Join-Path $repoRoot "src\Keyviz\Keyviz.csproj"

New-Item -ItemType Directory -Force -Path $certsDir | Out-Null
New-Item -ItemType Directory -Force -Path $distDir | Out-Null

# 1. Find or create self-signed code-signing certificate in CurrentUser\My
$cert = Get-ChildItem Cert:\CurrentUser\My -CodeSigningCert -ErrorAction SilentlyContinue |
    Where-Object { $_.Subject -eq $Subject -and $_.NotAfter -gt (Get-Date).AddDays(30) } |
    Sort-Object NotAfter -Descending |
    Select-Object -First 1

if (-not $cert) {
    Write-Host "Creating self-signed code-signing certificate: $Subject" -ForegroundColor Cyan
    $cert = New-SelfSignedCertificate `
        -Type CodeSigningCert `
        -Subject $Subject `
        -CertStoreLocation "Cert:\CurrentUser\My" `
        -HashAlgorithm SHA256 `
        -KeyLength 2048 `
        -KeyExportPolicy Exportable `
        -NotAfter (Get-Date).AddYears(5)
} else {
    Write-Host "Reusing existing certificate: $($cert.Thumbprint) (expires $($cert.NotAfter.ToString('yyyy-MM-dd')))" -ForegroundColor Green
}

# Export PUBLIC certificate only (no private key written to disk)
Export-Certificate -Cert $cert -FilePath $publicCer -Force | Out-Null
Write-Host "Public cert exported to: $publicCer"

# 2. Publish Release build to dist\
Write-Host "Publishing Release build to $distDir ..." -ForegroundColor Cyan
dotnet publish $projectPath -c Release -r win-x64 --no-self-contained -o $distDir
if ($LASTEXITCODE -ne 0) {
    throw "dotnet publish failed with exit code $LASTEXITCODE"
}

# 3. Locate signtool.exe
$signtool = Get-ChildItem "C:\Program Files (x86)\Windows Kits\10\bin" -Filter "signtool.exe" -Recurse -ErrorAction SilentlyContinue |
    Where-Object { $_.FullName -match "\\x64\\" } |
    Sort-Object FullName -Descending |
    Select-Object -First 1 -ExpandProperty FullName

$targets = @(
    (Join-Path $distDir "Keyviz.exe"),
    (Join-Path $distDir "Keyviz.dll"),
    (Join-Path $repoRoot "src\Keyviz\bin\Release\net8.0-windows\Keyviz.exe"),
    (Join-Path $repoRoot "src\Keyviz\bin\Release\net8.0-windows\Keyviz.dll")
) | Where-Object { Test-Path $_ }

foreach ($file in $targets) {
    if ($signtool) {
        Write-Host "Signing with signtool: $file" -ForegroundColor Cyan
        & $signtool sign /sha1 $cert.Thumbprint /fd SHA256 /tr $TimestampUrl /td SHA256 $file
        if ($LASTEXITCODE -ne 0) {
            Write-Warning "Timestamp server unreachable; signing without timestamp: $file"
            & $signtool sign /sha1 $cert.Thumbprint /fd SHA256 $file
            if ($LASTEXITCODE -ne 0) {
                throw "signtool failed on $file with exit code $LASTEXITCODE"
            }
        }
    } else {
        Write-Host "Signing with Set-AuthenticodeSignature: $file" -ForegroundColor Cyan
        $res = Set-AuthenticodeSignature -FilePath $file -Certificate $cert -HashAlgorithm SHA256 -TimestampServer $TimestampUrl
        if ($res.Status -eq "NotSigned") {
            Set-AuthenticodeSignature -FilePath $file -Certificate $cert -HashAlgorithm SHA256 | Out-Null
        }
    }
}

Write-Host "Setting Medium integrity level on $distDir and Release bin..." -ForegroundColor Cyan
& icacls $distDir /setintegritylevel "(OI)(CI)M" /Q | Out-Null
& icacls (Join-Path $distDir "Keyviz.exe") /setintegritylevel M /Q | Out-Null
& icacls (Join-Path $distDir "Keyviz.dll") /setintegritylevel M /Q | Out-Null
$relBin = Join-Path $repoRoot "src\Keyviz\bin\Release\net8.0-windows"
if (Test-Path $relBin) {
    & icacls $relBin /setintegritylevel "(OI)(CI)M" /Q | Out-Null
    if (Test-Path (Join-Path $relBin "Keyviz.exe")) {
        & icacls (Join-Path $relBin "Keyviz.exe") /setintegritylevel M /Q | Out-Null
    }
    if (Test-Path (Join-Path $relBin "Keyviz.dll")) {
        & icacls (Join-Path $relBin "Keyviz.dll") /setintegritylevel M /Q | Out-Null
    }
}

Write-Host "`n--- Signature Summary (dist\Keyviz.exe) ---" -ForegroundColor Green
$sig = Get-AuthenticodeSignature (Join-Path $distDir "Keyviz.exe")
[PSCustomObject]@{
    Path                 = $sig.Path
    Status               = $sig.Status
    StatusMessage        = $sig.StatusMessage
    SignatureType        = $sig.SignatureType
    Thumbprint           = $sig.SignerCertificate.Thumbprint
    Subject              = $sig.SignerCertificate.Subject
    NotAfter             = $sig.SignerCertificate.NotAfter
    TimeStamperSubject   = $sig.TimeStamperCertificate.Subject
} | Format-List
