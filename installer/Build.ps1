param(
    [string]$InnoCompiler,
    [string]$PythonBuilder,
    [string]$VCRuntimeDirectory,
    [ValidatePattern('(?-i:^[a-p]{32}\z)')]
    [string]$ChromeWebStoreId
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$artifacts = Join-Path $root 'artifacts'
$downloads = Join-Path $artifacts 'downloads'
$payload = Join-Path $artifacts 'payload'
$python = Join-Path $payload 'python'
$nara = Join-Path $payload 'nara'
New-Item -ItemType Directory -Force $downloads, $payload, $python, $nara | Out-Null
& (Join-Path $PSScriptRoot 'PackChromeExtension.ps1')

function Get-ReleaseFile($Url, $Destination, $Sha256) {
    if ((Test-Path -LiteralPath $Destination) -and
        (!$Sha256 -or (Get-FileHash -LiteralPath $Destination).Hash -eq $Sha256)) {
        return
    }

    New-Item -ItemType Directory -Force (Split-Path -Parent $Destination) | Out-Null
    $partial = "$Destination.partial"
    & curl.exe --fail --silent --show-error --location --retry 3 --connect-timeout 15 --max-time 300 --output $partial $Url
    if ($LASTEXITCODE -ne 0) { throw "Download failed: $Url" }
    if ($Sha256 -and (Get-FileHash -LiteralPath $partial).Hash -ne $Sha256) {
        throw "SHA-256 mismatch: $Url"
    }

    Move-Item -LiteralPath $partial -Destination $Destination -Force
}

$revision = '3bb6734'
$hub = "https://huggingface.co/YeeNyunn/nara-mini-v1/resolve/$revision"
$checksums = Join-Path $downloads "nara-$revision-SHA256SUMS"
Get-ReleaseFile "$hub/SHA256SUMS" $checksums
foreach ($line in Get-Content -LiteralPath $checksums) {
    if ($line -match '^([a-f0-9]{64})  (frontend/.+|onnx/shoon/.+|synthesize\.py|LICENSE|NOTICE)$') {
        $hash, $relativePath = $Matches[1], $Matches[2]
        Get-ReleaseFile "$hub/$relativePath" (Join-Path $nara $relativePath) $hash
    }
}

$sources = Join-Path $payload 'third-party-source'
$loaderRevision = '146599e29be31bf17d99f0bcb7dbb2f92aef3d95'
Get-ReleaseFile "https://codeload.github.com/thewh1teagle/espeakng-loader/tar.gz/$loaderRevision" (Join-Path $sources 'espeakng-loader-0.2.4.tar.gz')
Get-ReleaseFile 'https://codeload.github.com/espeak-ng/espeak-ng/tar.gz/refs/tags/1.52.0' (Join-Path $sources 'espeak-ng-1.52.0.tar.gz')
Get-ReleaseFile 'https://files.pythonhosted.org/packages/42/fa/9294d2f11890ca49d0bdac7a4da60cbe5686629bfd4987cae0ad75e051cc/phonemizer_fork-3.3.2.tar.gz' (Join-Path $sources 'phonemizer_fork-3.3.2.tar.gz') '10e16e827d0443b087062e21b55e805c00989cf1343b2e81e734cae5f6c0cf69'

$pythonZip = Join-Path $downloads 'python-3.12.10-embed-amd64.zip'
Get-ReleaseFile 'https://www.python.org/ftp/python/3.12.10/python-3.12.10-embed-amd64.zip' $pythonZip
Expand-Archive -LiteralPath $pythonZip -DestinationPath $python -Force
@('python312.zip', '.', 'Lib\site-packages', '..\nara', 'import site') |
    Set-Content -LiteralPath (Join-Path $python 'python312._pth') -Encoding ASCII
$installArgs = @('-m', 'pip', 'install', '--disable-pip-version-check', '--upgrade',
    '--target', (Join-Path $python 'Lib/site-packages'), '-r', (Join-Path $PSScriptRoot 'requirements.txt'))
if ($PythonBuilder) {
    & $PythonBuilder @installArgs
} else {
    & py -3.12 @installArgs
}
if ($LASTEXITCODE -ne 0) { throw 'Python dependency staging failed.' }

Copy-Item -LiteralPath (Join-Path $root 'engine/speak.py') -Destination $nara -Force
& dotnet publish (Join-Path $root 'app/OfflineSpeech.csproj') -c Release -r win-x64 --self-contained -o $payload
if ($LASTEXITCODE -ne 0) { throw 'WinUI publish failed.' }
if (!(Test-Path -LiteralPath (Join-Path $payload 'OfflineSpeech.pri'))) {
    throw 'The WinUI app resource index is missing from the installer payload.'
}

if (!$VCRuntimeDirectory) {
    $vswhere = Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio/Installer/vswhere.exe'
    if (Test-Path -LiteralPath $vswhere) {
        $desktopCrt = & $vswhere -all -prerelease -products '*' -find 'VC\Redist\MSVC\**\x64\Microsoft.VC*.CRT\msvcp140.dll' |
            Where-Object { $_ -notmatch '\\onecore\\' } | Select-Object -First 1
        if ($desktopCrt) { $VCRuntimeDirectory = Split-Path -Parent $desktopCrt }
    }
}

if (!$VCRuntimeDirectory -or !(Test-Path -LiteralPath (Join-Path $VCRuntimeDirectory 'msvcp140.dll'))) {
    throw 'Supply the Visual Studio x64 desktop CRT redistribution directory using -VCRuntimeDirectory.'
}

$crtFiles = Get-ChildItem -LiteralPath $VCRuntimeDirectory -File -Filter '*.dll'
$crtFiles | Copy-Item -Destination $payload -Force
$crtFiles | Copy-Item -Destination $python -Force

if (!$InnoCompiler) {
    $defaultCompiler = Join-Path ${env:ProgramFiles(x86)} 'Inno Setup 6/ISCC.exe'
    if (Test-Path -LiteralPath $defaultCompiler) {
        $InnoCompiler = $defaultCompiler
    }

    if (!$InnoCompiler) {
        $uninstallKeys = @('HKCU:/Software/Microsoft/Windows/CurrentVersion/Uninstall/*',
            'HKLM:/Software/Microsoft/Windows/CurrentVersion/Uninstall/*',
            'HKLM:/Software/WOW6432Node/Microsoft/Windows/CurrentVersion/Uninstall/*')
        $InnoCompiler = Get-ItemProperty $uninstallKeys -ErrorAction SilentlyContinue |
            Where-Object { $_.DisplayName -like 'Inno Setup*' -and $_.InstallLocation } |
            ForEach-Object { Join-Path $_.InstallLocation 'ISCC.exe' } |
            Where-Object { Test-Path -LiteralPath $_ } |
            Select-Object -First 1
    }

    if (!$InnoCompiler) {
        $innoSetup = Join-Path $downloads 'innosetup-6.5.4.exe'
        $innoDirectory = Join-Path $artifacts 'inno'
        $InnoCompiler = Join-Path $innoDirectory 'ISCC.exe'
        if (!(Test-Path -LiteralPath $InnoCompiler)) {
            Get-ReleaseFile 'https://github.com/jrsoftware/issrc/releases/download/is-6_5_4/innosetup-6.5.4.exe' $innoSetup
            if ((Get-AuthenticodeSignature -LiteralPath $innoSetup).Status -ne 'Valid') {
                throw 'The Inno Setup compiler installer signature could not be verified.'
            }
            $process = Start-Process -FilePath $innoSetup -ArgumentList @('/CURRENTUSER', '/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART', "/DIR=`"$innoDirectory`"") -WindowStyle Hidden -Wait -PassThru
            if ($process.ExitCode -ne 0) { throw 'Installing the Inno Setup compiler failed.' }
        }
    }
}

$compileArgs = @('/Qp')
if ($ChromeWebStoreId) {
    $storeOrigin = "chrome-extension://$ChromeWebStoreId/"
    $nativeHost = Get-Content -LiteralPath (Join-Path $PSScriptRoot 'NativeMessagingHost.json') -Raw | ConvertFrom-Json
    if ($storeOrigin -cnotin $nativeHost.allowed_origins) {
        $nativeHost.allowed_origins += $storeOrigin
    }

    $manifestPath = Join-Path $artifacts 'ChromeWebStoreNativeMessagingHost.json'
    $nativeHost | ConvertTo-Json | Set-Content -LiteralPath $manifestPath -Encoding ASCII
    $compileArgs += "/DChromeWebStoreId=$ChromeWebStoreId", "/DNativeHostManifest=$manifestPath"
}

& $InnoCompiler @compileArgs (Join-Path $PSScriptRoot 'OfflineSpeech.iss')
if ($LASTEXITCODE -ne 0) { throw 'Offline installer compilation failed.' }
