# Publica o Sistema Casa & Metas (self-contained, win-x64) e, se o Inno Setup existir, gera o instalador.
$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot

# Limpa a saída anterior para não publicar arquivos obsoletos junto.
Remove-Item -Recurse -Force -ErrorAction SilentlyContinue artifacts/publish

# Versão única: vem do Financas.App.csproj e é repassada ao instalador.
$versao = ([xml](Get-Content src/Financas.App/Financas.App.csproj -Raw)).Project.PropertyGroup.Version | Where-Object { $_ } | Select-Object -First 1
if (-not $versao) { throw "Não foi possível ler <Version> de Financas.App.csproj." }

dotnet publish src/Financas.App -c Release -r win-x64 --self-contained true -p:PublishSingleFile=false -o artifacts/publish
if ($LASTEXITCODE -ne 0) { throw "dotnet publish falhou (código $LASTEXITCODE)." }

# --- APK do app Android (opcional): sem projeto, workload ou keystore, avisa e segue sem APK. ---
function Publicar-Apk {
    if (-not (Test-Path src/Financas.Mobile)) { Write-Warning "src/Financas.Mobile não existe; pacote sem APK."; return }
    $workloads = (& dotnet workload list 2>$null) -join "`n"
    if ($workloads -notmatch 'maui-android') { Write-Warning "Workload maui-android não instalado; pacote sem APK."; return }
    $keystore = $env:CASAMETAS_KEYSTORE
    if (-not $keystore -or -not (Test-Path $keystore)) { Write-Warning "CASAMETAS_KEYSTORE não definido ou arquivo inexistente; pacote sem APK."; return }
    if (-not $env:CASAMETAS_KEYSTORE_SENHA) {
        # Pede a senha aqui mesmo (sem mostrar na tela), para não depender de defini-la antes no mesmo terminal.
        $segura = Read-Host "Senha do keystore (Enter vazio = gerar sem o app Android)" -AsSecureString
        $senha = [Net.NetworkCredential]::new('', $segura).Password
        if (-not $senha) { Write-Warning "Senha do keystore não informada; pacote sem APK."; return }
        $env:CASAMETAS_KEYSTORE_SENHA = $senha
    }

    # SDK do Android e JDK: variável do processo, senão a do usuário (terminais abertos antes de defini-la não a veem),
    # senão o local padrão. Passados explicitamente ao build.
    $sdk = @($env:ANDROID_HOME, [Environment]::GetEnvironmentVariable('ANDROID_HOME', 'User'), "$env:LOCALAPPDATA\Android\Sdk") |
        Where-Object { $_ -and (Test-Path $_) } | Select-Object -First 1
    if (-not $sdk) { Write-Warning "SDK do Android não encontrado (defina ANDROID_HOME); pacote sem APK."; return }
    $jdk = @($env:JAVA_HOME, [Environment]::GetEnvironmentVariable('JAVA_HOME', 'User')) +
        @(Get-ChildItem "$env:ProgramFiles\Microsoft" -Directory -Filter 'jdk-17*' -ErrorAction SilentlyContinue | ForEach-Object FullName) |
        Where-Object { $_ -and (Test-Path (Join-Path $_ 'bin\java.exe')) } | Select-Object -First 1
    if (-not $jdk) { Write-Warning "JDK 17 não encontrado (defina JAVA_HOME); pacote sem APK."; return }

    $saida = Join-Path $PSScriptRoot 'artifacts/apk'
    Remove-Item -Recurse -Force -ErrorAction SilentlyContinue $saida
    dotnet publish src/Financas.Mobile -f net10.0-android -c Release -p:AndroidPackageFormat=apk `
        "-p:AndroidSdkDirectory=$sdk" "-p:JavaSdkDirectory=$jdk" `
        -p:AndroidKeyStore=true -p:AndroidSigningKeyStore="$keystore" -p:AndroidSigningKeyAlias=casametas `
        "-p:AndroidSigningKeyPass=env:CASAMETAS_KEYSTORE_SENHA" "-p:AndroidSigningStorePass=env:CASAMETAS_KEYSTORE_SENHA" `
        -o $saida
    if ($LASTEXITCODE -ne 0) { Write-Warning "Publicação do APK falhou (código $LASTEXITCODE); pacote sem APK."; return }

    $apk = Get-ChildItem $saida -Filter *-Signed.apk -ErrorAction SilentlyContinue | Select-Object -First 1
    if (-not $apk) { $apk = Get-ChildItem $saida -Filter *.apk -ErrorAction SilentlyContinue | Select-Object -First 1 }
    if (-not $apk) { Write-Warning "Nenhum .apk encontrado em $saida; pacote sem APK."; return }

    $xml = [xml](Get-Content src/Financas.Mobile/Financas.Mobile.csproj -Raw)
    $codigo = $xml.Project.PropertyGroup.ApplicationVersion | Where-Object { $_ } | Select-Object -First 1
    if (-not $codigo) { Write-Warning "ApplicationVersion não encontrado no csproj do Mobile; pacote sem APK."; return }

    New-Item -ItemType Directory -Force artifacts/publish/app | Out-Null
    Copy-Item $apk.FullName artifacts/publish/app/CasaMetas.apk -Force
    Set-Content -Path artifacts/publish/app/versao.txt -Value "$codigo".Trim() -Encoding ascii -NoNewline
    Write-Host "APK incluído em artifacts\publish\app (versão $codigo)."
}
try { Publicar-Apk } catch { Write-Warning "Falha ao gerar o APK: $($_.Exception.Message). Pacote sem APK." }
$semApk = -not (Test-Path artifacts/publish/app/CasaMetas.apk)

# Inno Setup: CASAMETAS_ISCC (processo ou usuário), o PATH, o registro da instalação e os locais padrão.
$innoRegistro = Get-ItemProperty 'HKLM:\Software\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall\Inno Setup 6_is1',
    'HKLM:\Software\Microsoft\Windows\CurrentVersion\Uninstall\Inno Setup 6_is1',
    'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\Inno Setup 6_is1' -ErrorAction SilentlyContinue |
    ForEach-Object { $_.'Inno Setup: App Path' } | Where-Object { $_ } | ForEach-Object { Join-Path $_ 'ISCC.exe' }
$candidatos = @(
    $env:CASAMETAS_ISCC,
    [Environment]::GetEnvironmentVariable('CASAMETAS_ISCC', 'User'),
    (Get-Command ISCC.exe -ErrorAction SilentlyContinue | Select-Object -First 1 -ExpandProperty Source)
) + @($innoRegistro) + @(
    "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe",
    "$env:ProgramFiles\Inno Setup 6\ISCC.exe",
    "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe"
)
$iscc = $candidatos | Where-Object { $_ -and (Test-Path $_) } | Select-Object -First 1

if ($iscc) {
    & $iscc "/DAppVersion=$versao" "installer\Financas.iss"
    if ($LASTEXITCODE -ne 0) { throw "ISCC falhou (código $LASTEXITCODE)." }
    Write-Host "Instalador gerado em artifacts\installer\SistemaCasaMetasSetup-$versao.exe"
} else {
    Write-Host "Inno Setup não encontrado. Instale o Inno Setup 6 (https://jrsoftware.org/isinfo.php) ou defina CASAMETAS_ISCC com o caminho do ISCC.exe, e rode .\publish.ps1 novamente para gerar o instalador. Etapa ignorada."
}

if ($semApk) {
    Write-Host ""
    Write-Host "ATENÇÃO: este pacote saiu SEM o app Android (veja os avisos acima). O celular não terá app para baixar pelo QR code." -ForegroundColor Yellow
}
