#requires -Version 7.4
# SPDX-License-Identifier: GPL-3.0-or-later
# Loaded by build.ps1 on Windows only. Never signs, installs or submits a package.

function Get-QualaMakeAppx([string]$Staging, [switch]$Offline) {
    $id = 'microsoft.windows.sdk.buildtools'
    $sdkVersion = '10.0.26100.8249'
    $name = "$id.$sdkVersion.nupkg"
    $cache = Join-Path $root "build/$name"
    if (!(Test-Path -LiteralPath $cache)) {
        if ($Offline) { throw "Falta $name. Ejecuta la primera compilación de Microsoft Store con conexión." }
        Invoke-WebRequest "https://api.nuget.org/v3-flatcontainer/$id/$sdkVersion/$name" -OutFile "$Staging/$name"
        $package = "$Staging/$name"
    } else { $package = $cache }
    if ((Get-FileHash -LiteralPath $package -Algorithm SHA256).Hash -cne
        '1628C77D21ED187C4DB998B37B18E267A7F092AE755589E21110C14260B14960') {
        throw "Suma SHA-256 incorrecta en $package"
    }
    if ($package -ne $cache) { Copy-Item -LiteralPath $package -Destination $cache }
    # Use a new directory to avoid picking up stale DLLs from a previously extracted SDK.
    [IO.Compression.ZipFile]::ExtractToDirectory($package, "$Staging/sdk")
    return "$Staging/sdk/bin/10.0.26100.0/x64/makeappx.exe"
}

function Export-QualaStoreImage([string]$InputPath, [string]$OutputPath, [int]$Width, [int]$Height) {
    Add-Type -AssemblyName System.Drawing.Common
    $source = [Drawing.Image]::FromFile($InputPath)
    $bitmap = [Drawing.Bitmap]::new($Width, $Height)
    $graphics = [Drawing.Graphics]::FromImage($bitmap)
    try {
        $graphics.InterpolationMode = [Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
        $graphics.PixelOffsetMode = [Drawing.Drawing2D.PixelOffsetMode]::HighQuality
        $graphics.DrawImage($source, 0, 0, $Width, $Height)
        $bitmap.Save($OutputPath, [Drawing.Imaging.ImageFormat]::Png)
    } finally { $graphics.Dispose(); $bitmap.Dispose(); $source.Dispose() }
}

function New-QualaStorePackage([string]$Folder, [string]$Staging, [string]$Version, [switch]$Offline) {
    $makeappx = Get-QualaMakeAppx $Staging -Offline:$Offline
    $listing = "$Staging/listing"
    New-Item -ItemType Directory -Path "$Folder/Assets",$listing | Out-Null
    $icon = "$root/Quala.Desktop/Assets/quala.png"
    Export-QualaStoreImage $icon "$Folder/Assets/StoreLogo.png" 50 50
    Export-QualaStoreImage $icon "$Folder/Assets/Square44x44Logo.png" 44 44
    Export-QualaStoreImage $icon "$Folder/Assets/Square150x150Logo.png" 150 150
    Export-QualaStoreImage $icon "$listing/Quala-300.png" 300 300
    Export-QualaStoreImage "$root/Quala.Windows/Store/Hero.png" "$listing/Quala-1920x1080.png" 1920 1080
    $previous = $env:QUALA_STORE_SCREENSHOTS
    try {
        $env:QUALA_STORE_SCREENSHOTS = "$listing/screenshots"
        Invoke-QualaSdk test Quala.Tests -c Release --no-restore '-p:ProfessionalGemini=false' --filter 'FullyQualifiedName~StorePracticeAndSettings|FullyQualifiedName~StoreSkips'
    } finally { $env:QUALA_STORE_SCREENSHOTS = $previous }
    $screenshots = @(Get-ChildItem -LiteralPath "$listing/screenshots" -File -Filter '*.png')
    if ($screenshots.Count -ne 5) { throw 'Se esperaban cinco capturas de Quala.' }
    foreach ($file in $screenshots) {
        $image = [Drawing.Image]::FromFile($file.FullName)
        try {
            if ($image.Width -ne 1600 -or $image.Height -ne 1000 -or $file.Length -gt 50MB) {
                throw "Captura fuera de formato: $file"
            }
        } finally { $image.Dispose() }
    }
    [xml]$manifest = Get-Content -LiteralPath "$root/Quala.Windows/Store/AppxManifest.xml" -Raw
    $manifest.Package.Identity.Version = "$Version.0"
    $manifest.Save("$Folder/AppxManifest.xml")
    $name = "Quala-$Version-win-x64.msix"
    $report = & $makeappx pack /d $Folder /p "$Staging/$name" /h SHA256
    if ($LASTEXITCODE) { $report | Select-Object -Last 20 | Out-Host; throw 'MakeAppx no pudo crear el paquete.' }

    # Unpack with semantic validation enabled and compare every file, including
    # the models, native dependencies, notices and the actual Store identity.
    $check = "$Staging/unpacked"
    $report = & $makeappx unpack /p "$Staging/$name" /d $check
    if ($LASTEXITCODE) { $report | Select-Object -Last 20 | Out-Host; throw 'MakeAppx no pudo validar y extraer el paquete.' }
    foreach ($file in Get-ChildItem -LiteralPath $Folder -Recurse -File -Force) {
        $relative = [IO.Path]::GetRelativePath($Folder, $file.FullName)
        if ((Get-FileHash -LiteralPath $file.FullName).Hash -ne (Get-FileHash -LiteralPath "$check/$relative").Hash) {
            throw "Archivo diferente en MSIX: $relative"
        }
    }
    $destination = "$root/dist/store/$Version"
    New-Item -ItemType Directory -Path "$destination/listing/screenshots" -Force | Out-Null
    Copy-Item -LiteralPath "$Staging/$name" -Destination $destination -Force
    Copy-Item -LiteralPath $screenshots.FullName -Destination "$destination/listing/screenshots" -Force
    Copy-Item -LiteralPath "$listing/Quala-300.png","$listing/Quala-1920x1080.png","$root/STORE.md" -Destination "$destination/listing" -Force
    $hash = (Get-FileHash -LiteralPath "$Staging/$name").Hash.ToLowerInvariant()
    Set-Content -LiteralPath "$destination/SHA256-Store.txt" -Value "$hash  $name" -Encoding utf8NoBOM
    Test-QualaHashes "$destination/SHA256-Store.txt" @($name)
    Write-Host "MSIX verificado para Partner Center en $destination/$name"
}
