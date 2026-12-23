param(
    [string]$OutputDirectory = (Join-Path $PSScriptRoot '..\dist'),
    [string]$IsccPath,
    [switch]$Sign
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
        Where-Object { $_.Subject -eq 'CN=Keyviz Native Local Dev' -and $_.NotAfter -gt (Get-Date) } |
        Sort-Object NotAfter -Descending | Select-Object -First 1
    $signTool = Get-ChildItem (Join-Path $programFilesX86 'Windows Kits\10\bin') -Filter signtool.exe -Recurse -ErrorAction SilentlyContinue |
        Where-Object { $_.FullName -match '\\x64\\' } |
        Sort-Object FullName -Descending | Select-Object -First 1
    if (-not $cert -or -not $signTool) {
        throw 'Signing requires the existing Keyviz local code-signing certificate and Windows SDK SignTool.'
    }
}

$destination = (New-Item -ItemType Directory -Path $OutputDirectory -Force).FullName
$tempRoot = (Resolve-Path -LiteralPath ([IO.Path]::GetTempPath())).Path.TrimEnd('\')
$publishDir = (New-Item -ItemType Directory -Path (Join-Path $tempRoot ("keyviz-publish-" + [guid]::NewGuid()))).FullName

try {
    dotnet publish $project -c Release -r win-x64 --self-contained -o $publishDir -p:DebugType=None -p:DebugSymbols=false
    if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed with exit code $LASTEXITCODE." }

    if ($Sign) {
        & $signTool.FullName sign /sha1 $cert.Thumbprint /fd SHA256 (Join-Path $publishDir 'Keyviz.exe') (Join-Path $publishDir 'Keyviz.dll')
        if ($LASTEXITCODE -ne 0) { throw "Application signing failed with exit code $LASTEXITCODE." }
    }

    & $IsccPath /Qp "/DPublishDir=$publishDir" "/O$destination" $setupScript
    if ($LASTEXITCODE -ne 0) { throw "Inno Setup failed with exit code $LASTEXITCODE." }

    $installer = Join-Path $destination 'Keyviz-Native-Setup-x64.exe'
    if ($Sign) {
        & $signTool.FullName sign /sha1 $cert.Thumbprint /fd SHA256 $installer
        if ($LASTEXITCODE -ne 0) { throw "Installer signing failed with exit code $LASTEXITCODE." }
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
