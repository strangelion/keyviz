param(
    [string]$OutputDirectory = (Join-Path $PSScriptRoot '..\dist'),
    [string]$IsccPath,
    [switch]$Sign,
    [ValidatePattern('^[0-9a-f]{40}$')][string]$SigningThumbprint,
    [string]$TimestampUrl
)

$ErrorActionPreference = 'Stop'
$project = Join-Path $PSScriptRoot '..\src\Keyviz\Keyviz.csproj'
$setupScript = Join-Path $PSScriptRoot 'keyviz-installer.iss'
$programFilesX86 = [Environment]::GetEnvironmentVariable('ProgramFiles(x86)')

if (-not $IsccPath) {
    $iscc = Get-Command ISCC.exe -ErrorAction SilentlyContinue
    $IsccPath = @(
        $iscc.Source
        (Join-Path $env:LOCALAPPDATA 'Programs\Inno Setup 6\ISCC.exe')
        (Join-Path $programFilesX86 'Inno Setup 6\ISCC.exe')
        (Join-Path $env:ProgramFiles 'Inno Setup 6\ISCC.exe')
    ) | Where-Object { $_ -and (Test-Path -LiteralPath $_ -PathType Leaf) } | Select-Object -First 1
}
if (-not $IsccPath) {
    throw 'Inno Setup 6 with the Simplified Chinese language file is required. Use -IsccPath to specify ISCC.exe.'
}

if ($Sign) {
    $cert = Get-ChildItem Cert:\CurrentUser\My -CodeSigningCert |
        Where-Object {
            $_.HasPrivateKey -and $_.NotAfter -gt (Get-Date) -and
            (($SigningThumbprint -and $_.Thumbprint -eq $SigningThumbprint) -or
             (!$SigningThumbprint -and $_.Subject -eq 'CN=Keyviz Native Local Dev'))
        } |
        Sort-Object NotAfter -Descending | Select-Object -First 1
    $signTool = Get-ChildItem (Join-Path $programFilesX86 'Windows Kits\10\bin') -Filter signtool.exe -Recurse -ErrorAction SilentlyContinue |
        Where-Object { $_.FullName -match '\\x64\\' } |
        Sort-Object FullName -Descending | Select-Object -First 1
    if (-not $cert -or -not $signTool) {
        throw 'Signing requires the selected code-signing certificate and Windows SDK SignTool.'
    }
}

function Invoke-PackageSigning {
    param([string[]]$Paths)

    $arguments = @('sign', '/sha1', $cert.Thumbprint, '/fd', 'SHA256')
    if ($TimestampUrl) { $arguments += @('/tr', $TimestampUrl, '/td', 'SHA256') }
    & $signTool.FullName @arguments @Paths
    if ($LASTEXITCODE -ne 0) { throw "SignTool failed with exit code $LASTEXITCODE." }

    if ($TimestampUrl) {
        & $signTool.FullName verify /pa /tw @Paths
        if ($LASTEXITCODE -ne 0) { throw "Signature verification failed with exit code $LASTEXITCODE." }

        foreach ($path in $Paths) {
            $signature = Get-AuthenticodeSignature -LiteralPath $path
            if ($signature.Status -ne 'Valid' -or $signature.SignerCertificate.Thumbprint -ne $cert.Thumbprint -or
                !$signature.TimeStamperCertificate) {
                throw "The expected signature and timestamp are missing from $path."
            }
        }
    }
}

$destination = (New-Item -ItemType Directory -Path $OutputDirectory -Force).FullName
$tempRoot = (Resolve-Path -LiteralPath ([IO.Path]::GetTempPath())).Path.TrimEnd('\')
$publishDir = (New-Item -ItemType Directory -Path (Join-Path $tempRoot ("keyviz-publish-" + [guid]::NewGuid()))).FullName

try {
    dotnet publish $project -c Release -r win-x64 --self-contained -o $publishDir -p:DebugType=None -p:DebugSymbols=false
    if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed with exit code $LASTEXITCODE." }

    if ($Sign) {
        Invoke-PackageSigning -Paths @((Join-Path $publishDir 'Keyviz.exe'), (Join-Path $publishDir 'Keyviz.dll'))
    }

    & $IsccPath /Qp "/DPublishDir=$publishDir" "/O$destination" $setupScript
    if ($LASTEXITCODE -ne 0) { throw "Inno Setup failed with exit code $LASTEXITCODE." }

    $installer = Join-Path $destination 'Keyviz-Native-Setup-x64.exe'
    if ($Sign) {
        Invoke-PackageSigning -Paths @($installer)
    }
    Get-Item -LiteralPath $installer
}
finally {
    $resolvedPublishDir = (Resolve-Path -LiteralPath $publishDir).Path
    if ((Split-Path -Parent $resolvedPublishDir) -eq $tempRoot -and
        (Split-Path -Leaf $resolvedPublishDir) -match '^keyviz-publish-[0-9a-f-]{36}$') {
        Remove-Item -LiteralPath $resolvedPublishDir -Recurse -Force
    }
}
