# Publica o Sistema Casa & Metas (self-contained, win-x64) e, se o Inno Setup existir, gera o instalador.
$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot

# Limpa a saída anterior para não publicar arquivos obsoletos junto.
Remove-Item -Recurse -Force -ErrorAction SilentlyContinue artifacts/publish

dotnet publish src/Financas.App -c Release -r win-x64 --self-contained true -p:PublishSingleFile=false -o artifacts/publish
if ($LASTEXITCODE -ne 0) { throw "dotnet publish falhou (código $LASTEXITCODE)." }

$candidatos = @(
    "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe",
    "$env:ProgramFiles\Inno Setup 6\ISCC.exe",
    "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe"
)
$iscc = $candidatos | Where-Object { $_ -and (Test-Path $_) } | Select-Object -First 1

if ($iscc) {
    & $iscc "installer\Financas.iss"
    if ($LASTEXITCODE -ne 0) { throw "ISCC falhou (código $LASTEXITCODE)." }
    Write-Host "Instalador gerado em artifacts\installer\SistemaCasaMetasSetup-1.0.0.exe"
} else {
    Write-Host "Inno Setup não encontrado. Instale o Inno Setup 6 (https://jrsoftware.org/isinfo.php) e rode .\publish.ps1 novamente para gerar o instalador. Etapa ignorada."
}
