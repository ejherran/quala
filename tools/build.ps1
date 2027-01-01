#requires -Version 7.4
# SPDX-License-Identifier: GPL-3.0-or-later
param(
    [ValidateSet('All','Windows','Linux','MacOS')] [string]$Target = 'All',
    [switch]$Offline, [switch]$SkipArchive, [switch]$ProfessionalGemini, [switch]$MicrosoftStore
)
$ErrorActionPreference = 'Stop'
. "$PSScriptRoot/packaging.ps1"
if ($MicrosoftStore) {
    if (!$IsWindows -or $Target -notin 'Windows','All' -or $SkipArchive -or $ProfessionalGemini) {
        throw 'Microsoft Store requiere Windows y la edición general con archivos de distribución.'
    }
    . "$PSScriptRoot/store.ps1"
}

function Copy-QualaNotices([string]$folder, [string]$project) {
    $destination = Join-Path $folder 'licenses'
    New-Item -ItemType Directory -Path $destination -Force | Out-Null
    Copy-Item -Path 'licenses/*.txt' -Destination $destination -Force
    Copy-Item -LiteralPath LICENSE,README.md,CREDITOS.md,PRIVACY.md,THIRD_PARTY_NOTICES.md,CONTRIBUTING.md,SECURITY.md,RELEASE.md,STORE.md -Destination $folder -Force
    $assets = Get-Content "$project/obj/project.assets.json" -Raw | ConvertFrom-Json -AsHashtable
    $packages = @($assets.libraries.Values | Where-Object type -eq 'package' | ForEach-Object path)
    $runtime = Get-Content "$folder/Quala.runtimeconfig.json" -Raw | ConvertFrom-Json
    $rid = (Select-Xml -Path "$project/$project.csproj" -XPath '//RuntimeIdentifier').Node.InnerText
    $runtimeVersion = $runtime.runtimeOptions.includedFrameworks[0].version
    $packages += "microsoft.netcore.app.runtime.$rid/$runtimeVersion"
    foreach ($item in $packages) {
        $package = Join-Path $env:NUGET_PACKAGES $item
        if (!(Test-Path -LiteralPath $package)) { throw "Falta el paquete $item para obtener sus avisos." }
        foreach ($file in Get-ChildItem -LiteralPath $package -File) {
            if ($file.Name -match '^(license|third-?party-?notices?|notice)(\.(txt|md))?$') {
                $name = $item.Replace('/','-') + '-' + $file.Name
                Copy-Item -LiteralPath $file.FullName -Destination (Join-Path $destination $name) -Force
            }
        }
    }
    foreach ($required in @('LICENSE','PRIVACY.md','THIRD_PARTY_NOTICES.md','Branding/google-translate.png',
            'Branding/google-color-short.png','Branding/google-white-short.png',
            'licenses/Apache-2.0.txt','licenses/CC-BY-4.0.txt','licenses/Inter-OFL.txt',
            "licenses/microsoft.netcore.app.runtime.$rid-$runtimeVersion-LICENSE.TXT")) {
        if (!(Test-Path -LiteralPath (Join-Path $folder $required) -PathType Leaf)) { throw "Falta $required" }
    }
}

function New-QualaMacBundle([string]$contents) {
    Copy-Item -LiteralPath Quala.MacOS/Info.plist -Destination $contents -Force
    $resources = New-Item -ItemType Directory -Path "$contents/Resources" -Force
    # An ic08 element contains the original 256 x 256 PNG.
    $png = [IO.File]::ReadAllBytes("$root/Quala.Desktop/Assets/quala.png")
    $icon = [IO.File]::Create("$resources/Quala.icns")
    try {
        foreach ($part in @('icns','ic08')) {
            $icon.Write([Text.Encoding]::ASCII.GetBytes($part))
            $size = $png.Length + $(if ($part -eq 'icns') { 16 } else { 8 })
            $icon.Write([BitConverter]::GetBytes([Net.IPAddress]::HostToNetworkOrder([int]$size)))
        }
        $icon.Write($png)
    } finally { $icon.Dispose() }
}

function New-QualaTar([string]$source, [string]$archive) {
    # Set Unix executable bits explicitly, even when cross-publishing from Windows.
    $file = [IO.File]::Create($archive)
    $gzip = [IO.Compression.GZipStream]::new($file,[IO.Compression.CompressionLevel]::Fastest)
    $writer = [System.Formats.Tar.TarWriter]::new($gzip)
    try {
        $parent = Split-Path -Parent $source
        foreach ($item in Get-ChildItem -LiteralPath $source -Recurse -File -Force) {
            $name = [IO.Path]::GetRelativePath($parent,$item.FullName).Replace('\','/')
            $entry = [System.Formats.Tar.PaxTarEntry]::new([System.Formats.Tar.TarEntryType]::RegularFile,$name)
            $entry.Mode = if ($item.Name -in 'Quala','createdump') { 493 } else { 420 }
            $entry.DataStream = $item.OpenRead()
            try { $writer.WriteEntry($entry) } finally { $entry.DataStream.Dispose() }
        }
    } finally { $writer.Dispose(); $gzip.Dispose(); $file.Dispose() }
}

Push-Location $root
try {
    & "$PSScriptRoot/models.ps1" -Offline:$Offline
    $version = (Select-Xml -Path Directory.Build.props -XPath '//Version').Node.InnerText
    $profile = if ($ProfessionalGemini) { '-professional' } else { '' }
    $release = Join-Path $root "dist/releases/$version$profile"
    # Keep enough path space for the native ONNX libraries on Windows.
    $staging = Join-Path $root ("build/p-" + [Guid]::NewGuid().ToString('N').Substring(0,10))
    New-Item -ItemType Directory -Path $staging | Out-Null
    $artifacts = @()
    $source = if ($Offline) { $env:NUGET_PACKAGES } else { 'https://api.nuget.org/v3/index.json' }
    if (!$SkipArchive) {
        # Avalonia's item definitions are imported during restore. The source
        # package contains every project, even for a single-platform release.
        Invoke-QualaSdk restore Quala.slnx --locked-mode --source $source "-p:ProfessionalGemini=$($ProfessionalGemini.IsPresent)"
        New-Item -ItemType Directory -Path $release -Force | Out-Null
        $sourceName = "Quala-$version$profile-source.zip"
        New-QualaSources "$staging/$sourceName" -ProfessionalGemini:$ProfessionalGemini
        $artifacts += $sourceName
    }
    $platforms = [ordered]@{ Windows='win-x64'; Linux='linux-x64'; MacOS='osx-arm64' }
    foreach ($platform in $platforms.Keys) {
        if ($Target -ne 'All' -and $Target -ne $platform) { continue }
        $rid = $platforms[$platform]
        $project = "Quala.$platform"
        $path = "$project/$project.csproj"
        $base = Join-Path $staging "Quala-$version$profile-$rid"
        $folder = switch ($platform) {
            Windows { $base }
            MacOS   { "$base/Quala.app/Contents/MacOS" }
            Linux   { $base }
        }
        if ($SkipArchive) {
            Invoke-QualaSdk restore $path --locked-mode --source $source "-p:ProfessionalGemini=$($ProfessionalGemini.IsPresent)"
        }
        Invoke-QualaSdk publish $path --no-restore -c Release -o $folder '-p:DebugType=None' "-p:ProfessionalGemini=$($ProfessionalGemini.IsPresent)"
        Copy-QualaNotices $folder $project
        if ($platform -eq 'MacOS') { New-QualaMacBundle "$base/Quala.app/Contents" }
        if ($rid -eq [Runtime.InteropServices.RuntimeInformation]::RuntimeIdentifier) {
            $exe = if ($IsWindows) { "$folder/Quala.exe" } else { "$folder/Quala" }
            & $exe --self-test | Out-Host
            if ($LASTEXITCODE -ne 0) { throw "Falló la prueba del paquete $rid." }
            Write-Host "Prueba local superada en $rid."
        }
        if ($SkipArchive) {
            Write-Host "Aplicación compilada en $folder"
            continue
        }
        if ($platform -eq 'Windows') {
            $archive = "$base.zip"
            [IO.Compression.ZipFile]::CreateFromDirectory($folder,$archive,[IO.Compression.CompressionLevel]::Fastest,$true)
            if ($MicrosoftStore) {
                # Only add package metadata after archiving the portable build.
                New-QualaStorePackage -Folder $folder -Staging $staging -Version $version -Offline:$Offline
            }
        } else {
            $archive = "$base.tar.gz"
            $sourceDir = if ($platform -eq 'MacOS') { "$base/Quala.app" } else { $base }
            New-QualaTar $sourceDir $archive
        }
        $artifacts += Split-Path -Leaf $archive
    }
    if (!$SkipArchive) {
        $hashes = foreach ($name in $artifacts) {
            Move-Item -LiteralPath "$staging/$name" -Destination "$release/$name" -Force
            $hash = (Get-FileHash -LiteralPath "$release/$name" -Algorithm SHA256).Hash.ToLowerInvariant()
            "$hash  $name"
        }
        Set-Content -LiteralPath "$release/SHA256-$Target.txt" -Value $hashes -Encoding utf8NoBOM
        Test-QualaHashes "$release/SHA256-$Target.txt" $artifacts
        Remove-QualaStaging $staging
        Write-Host "Paquetes, fuentes y sumas SHA-256 en $release"
    }
} finally { Pop-Location }
