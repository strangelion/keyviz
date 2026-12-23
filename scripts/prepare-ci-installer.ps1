$ErrorActionPreference = 'Stop'

$innoDirectory = Join-Path ([Environment]::GetFolderPath('ProgramFilesX86')) 'Inno Setup 6'
$iscc = Join-Path $innoDirectory 'ISCC.exe'
if (!(Test-Path -LiteralPath $iscc -PathType Leaf)) {
    throw 'Inno Setup 6 is missing from the runner image.'
}

$languageFile = Join-Path $innoDirectory 'Languages\ChineseSimplified.isl'
if (!(Test-Path -LiteralPath $languageFile -PathType Leaf)) {
    $translation = 'https://raw.githubusercontent.com/jrsoftware/issrc/cfdf48923178df4b4f040e038b423aa555a61ffc/Files/Languages/Unofficial/ChineseSimplified.isl'
    Invoke-WebRequest -Uri $translation -OutFile $languageFile
}

$iscc
