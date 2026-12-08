$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$extension = Join-Path $root 'browser-extension'
$artifacts = Join-Path $root 'artifacts'
$manifest = Get-Content -LiteralPath (Join-Path $extension 'manifest.json') -Raw | ConvertFrom-Json
$staging = Join-Path ([IO.Path]::GetTempPath()) "OfflineSpeech-Chrome-$([Guid]::NewGuid().ToString('N'))"
$zip = Join-Path $artifacts "OfflineSpeech-Chrome-Web-Store-$($manifest.version).zip"

New-Item -ItemType Directory -Force $staging, $artifacts | Out-Null
try {
    $manifest.PSObject.Properties.Remove('key')
    $manifest | ConvertTo-Json -Depth 10 | Set-Content -LiteralPath (Join-Path $staging 'manifest.json') -Encoding ASCII
    $files = @($manifest.background.service_worker) + @($manifest.content_scripts.js) + @($manifest.icons.PSObject.Properties.Value)
    foreach ($file in $files | Select-Object -Unique) {
        $destination = Join-Path $staging $file
        New-Item -ItemType Directory -Force (Split-Path -Parent $destination) | Out-Null
        Copy-Item -LiteralPath (Join-Path $extension $file) -Destination $destination
    }

    Compress-Archive -Path (Join-Path $staging '*') -DestinationPath $zip -Force
    Write-Output $zip
} finally {
    $resolvedStaging = (Resolve-Path -LiteralPath $staging).Path
    if ($resolvedStaging -eq [IO.Path]::GetFullPath($staging)) {
        Remove-Item -LiteralPath $resolvedStaging -Recurse -Force
    }
}
