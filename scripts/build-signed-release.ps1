param(
    [Parameter(Mandatory)][ValidatePattern('^v[0-9]+\.[0-9]+\.[0-9]+$')][string]$Tag
)

$ErrorActionPreference = 'Stop'
if ($env:RUNNER_ENVIRONMENT -ne 'github-hosted') {
    throw 'This script requires a disposable GitHub-hosted Windows runner.'
}

$projectPath = Join-Path $PSScriptRoot '..\src\Keyviz\Keyviz.csproj'
$project = [xml](Get-Content -LiteralPath $projectPath -Raw)
$version = $Tag.Substring(1)
if ($project.Project.PropertyGroup.Version -ne $version) {
    throw "The tag $Tag must match the version in Keyviz.csproj."
}

if (!$env:KEYVIZ_SIGNING_PFX -or !$env:KEYVIZ_SIGNING_PASSWORD -or
    $env:KEYVIZ_SIGNING_THUMBPRINT -notmatch '^[0-9a-f]{40}$') {
    throw 'The release environment is missing its signing secrets or certificate thumbprint.'
}

$iscc = & (Join-Path $PSScriptRoot 'prepare-ci-installer.ps1')
$output = Join-Path $PSScriptRoot '..\dist'
$pfx = Join-Path $env:RUNNER_TEMP ("keyviz-signing-" + [guid]::NewGuid() + ".pfx")
$rootStore = [Security.Cryptography.X509Certificates.X509Store]::new('Root', 'LocalMachine')
$signingCert = $null
$trustedHere = $false
try {
    $pfxBytes = [Convert]::FromBase64String($env:KEYVIZ_SIGNING_PFX)
    $password = ConvertTo-SecureString $env:KEYVIZ_SIGNING_PASSWORD -AsPlainText -Force
    Remove-Item Env:\KEYVIZ_SIGNING_PFX,Env:\KEYVIZ_SIGNING_PASSWORD
    [IO.File]::WriteAllBytes($pfx, $pfxBytes)
    [Array]::Clear($pfxBytes, 0, $pfxBytes.Length)

    $signingCert = Import-PfxCertificate -FilePath $pfx -Password $password -CertStoreLocation Cert:\CurrentUser\My
    Remove-Item -LiteralPath $pfx
    if (@($signingCert).Count -ne 1 -or !$signingCert.HasPrivateKey -or
        $signingCert.Thumbprint -ne $env:KEYVIZ_SIGNING_THUMBPRINT -or $signingCert.Subject -ne $signingCert.Issuer) {
        throw 'The signing secret must contain the configured self-signed release certificate.'
    }

    # Trust the pinned public certificate only on this runner for Authenticode verification.
    $publicCert = [Security.Cryptography.X509Certificates.X509Certificate2]::new($signingCert.RawData)
    $rootStore.Open([Security.Cryptography.X509Certificates.OpenFlags]::ReadWrite)
    if (!$rootStore.Certificates.Find('FindByThumbprint', $publicCert.Thumbprint, $false).Count) {
        $rootStore.Add($publicCert)
        $trustedHere = $true
    }

    & (Join-Path $PSScriptRoot 'build-installer.ps1') -IsccPath $iscc -OutputDirectory $output -Sign `
        -SigningThumbprint $signingCert.Thumbprint -TimestampUrl 'https://timestamp.digicert.com' | Out-Null

    $installerName = "Keyviz-Native-Setup-$version-x64.exe"
    Rename-Item -LiteralPath (Join-Path $output 'Keyviz-Native-Setup-x64.exe') -NewName $installerName
    $hash = (Get-FileHash -LiteralPath (Join-Path $output $installerName) -Algorithm SHA256).Hash.ToLowerInvariant()
    [IO.File]::WriteAllText((Join-Path $output 'SHA256SUMS.txt'), "$hash  $installerName" + [char]10, [Text.Encoding]::ASCII)
}
finally {
    if (Test-Path -LiteralPath $pfx) { Remove-Item -LiteralPath $pfx }
    if ($trustedHere) { $rootStore.Remove($publicCert) }
    $rootStore.Dispose()
    foreach ($cert in $signingCert) {
        Remove-Item -LiteralPath "Cert:\CurrentUser\My\$($cert.Thumbprint)" -DeleteKey
    }
}
