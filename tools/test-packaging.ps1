#requires -Version 7.4
# SPDX-License-Identifier: GPL-3.0-or-later
param([switch]$Offline, [switch]$InventoryOnly, [switch]$CheckIndex)
$ErrorActionPreference = 'Stop'
. "$PSScriptRoot/packaging.ps1"

function Get-QualaArchiveNames([string]$path) {
    $zip = [IO.Compression.ZipFile]::OpenRead($path)
    try {
        foreach ($entry in $zip.Entries) {
            if (!$entry.FullName.StartsWith("Quala-$version/", [StringComparison]::Ordinal) -or
                $entry.FullName -match '\\|(^|/)\.\.?/|//|:') { throw "Ruta ZIP inválida: $($entry.FullName)" }
            $entry.FullName.Substring("Quala-$version/".Length)
        }
    } finally { $zip.Dispose() }
}

function Test-QualaManifestValidation([string]$work) {
    $name = 'fixture.zip'
    $data = Join-Path $work $name
    $manifest = Join-Path $work 'SHA256-test.txt'
    Set-Content -LiteralPath $data -Value 'Quala'
    $line = (Get-FileHash -LiteralPath $data).Hash + "  $name"
    Set-Content -LiteralPath $manifest -Value $line
    Test-QualaHashes $manifest @($name)
    foreach ($bad in @("$line`n$line", $line.Replace($name,"../$name"), $line.Substring(1), "$line.bak", "")) {
        Set-Content -LiteralPath $manifest -Value $bad
        try { Test-QualaHashes $manifest @($name) }
        catch { continue }
        throw 'Se aceptó un manifiesto de sumas inválido.'
    }
    Set-Content -LiteralPath $manifest -Value $line
    Add-Content -LiteralPath $data -Value 'otra versión'
    try { Test-QualaHashes $manifest @($name) }
    catch { Write-Host 'Verificadas sumas incompletas, duplicadas, rutas y contenido alterado.'; return }
    throw 'Se aceptó un paquete modificado después de calcular su suma.'
}

function Test-QualaNestedInputs([string]$work, [string[]]$original) {
    # Change the extracted copy only. The second ZIP is generated without .git.
    $files = @('Quala.Core/Models/Parts/Example.cs','Quala.Desktop/Views/Shared/Example.axaml',
        'Quala.Core/Feature/Parts/embedded.txt','Quala.Desktop/Views/Shared/icon.png')
    $junk = @('Quala.Core/bin/Debug/Old.cs','Quala.Core/obj/Generated.cs','Quala.Core/Feature/settings.json','models/sample.txt',
        'Quala.Core/Feature/NotCompiled.cs','Quala.Core/Feature/settings.json.damaged-backup',
        'Quala.Core/Feature/.env','Quala.Core/Feature/key.pem','Quala.Core/Feature/ignored.txt')
    foreach ($name in ($files + $junk)) {
        $path = Join-Path $PWD $name
        [IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($path)) | Out-Null
        [IO.File]::WriteAllText($path, 'test')
    }
    Set-Content -LiteralPath $files[0] -Value 'namespace Quala.Core.Feature; internal sealed class Example {}'
    Set-Content -LiteralPath $files[1] -Value '<Styles xmlns="https://github.com/avaloniaui" />'
    Copy-Item -LiteralPath 'Quala.Desktop/Assets/quala.png' -Destination $files[3] -Force
    foreach ($pair in @{
        'Quala.Core/Quala.Core.csproj' = '<Compile Remove="Feature/NotCompiled.cs"/><EmbeddedResource Include="Feature/Parts/embedded.txt"/>'
        'Quala.Desktop/Quala.Desktop.csproj' = '<AvaloniaResource Include="Views/Shared/icon.png"/>'
    }.GetEnumerator()) {
        $xml = Get-Content -LiteralPath $pair.Key -Raw
        $xml.Replace('</Project>', "<ItemGroup>$($pair.Value)</ItemGroup></Project>") |
            Set-Content -LiteralPath $pair.Key -Encoding utf8NoBOM
    }
    $probe = Join-Path $work 'nested.zip'
    # Exercise the macOS /var -> /private/var case on Unix runners too.
    # Only the root has an alias. Links inside the project remain forbidden.
    if ($IsWindows) { New-QualaSources $probe }
    else {
        $aliasPath = Join-Path $work 'source-alias'
        [IO.Directory]::CreateSymbolicLink($aliasPath, $PWD.ProviderPath) | Out-Null
        Push-Location -LiteralPath $aliasPath
        try { New-QualaSources $probe }
        finally { Pop-Location; [IO.Directory]::Delete($aliasPath) }
    }
    $names = @(Get-QualaArchiveNames $probe)
    $delta = Compare-Object ($original + $files) $names -CaseSensitive
    if ($delta) { throw "El inventario de la prueba anidada difiere: $($delta.InputObject -join ', ')" }
    Write-Host 'Comprobadas clases, vistas y recursos anidados sin archivos locales ni generados.'

    $large = Join-Path $PWD 'oversized.txt'
    $stream = [IO.File]::Create($large)
    try { $stream.SetLength(5MB + 1) } finally { $stream.Dispose() }
    $blocked = @($large, '../source.zip', 'models/sample.txt', 'Quala.Core/obj/Generated.cs', 'Quala.Core/Feature/settings.json',
        'Quala.Core/Feature/settings.json.damaged-backup', 'Quala.Core/Feature/.env', 'Quala.Core/Feature/key.pem')
    foreach ($name in $blocked) {
        if (!(Test-Path -LiteralPath $name -PathType Leaf)) { throw "Falta el caso de prueba $name" }
        try { $null = Resolve-QualaSource $name }
        catch { continue }
        throw "Se aceptó una ruta no permitida: $name"
    }
    Write-Host 'Verificados límites de tamaño, rutas externas, datos privados y archivos generados.'
}

Push-Location $root
try {
    $version = (Select-Xml -Path Directory.Build.props -XPath '//Version').Node.InnerText
    $source = if ($Offline) { $env:NUGET_PACKAGES } else { 'https://api.nuget.org/v3/index.json' }
    if (!$InventoryOnly) { & "$PSScriptRoot/models.ps1" -Offline:$Offline }
    Invoke-QualaSdk restore Quala.slnx --locked-mode --source $source

    $work = [IO.Directory]::CreateTempSubdirectory('quala-check-').FullName
    Test-QualaManifestValidation $work
    $archive = Join-Path $work 'source.zip'
    New-QualaSources $archive
    $original = @(Get-QualaArchiveNames $archive)
    if ($CheckIndex) {
        $tracked = @(git -c core.quotepath=false ls-files)
        if ($LASTEXITCODE -or !$tracked.Count) { throw 'Se requiere el índice de Git.' }
        $delta = Compare-Object $tracked $original -CaseSensitive
        if ($delta) { throw "Diferencias entre Git y las fuentes: $($delta.InputObject -join ', ')" }
        git diff --quiet --
        if ($LASTEXITCODE) { throw 'El directorio de trabajo difiere del índice de Git.' }
        Write-Host 'El ZIP corresponde a los archivos del índice de Git.'
    }
    [IO.Compression.ZipFile]::ExtractToDirectory($archive, $work)
    $clean = Join-Path $work "Quala-$version"
    foreach ($name in $original) {
        $a = Get-FileHash -LiteralPath (Join-Path $root $name)
        $b = Get-FileHash -LiteralPath (Join-Path $clean $name)
        if ($a.Hash -ne $b.Hash) { throw "El archivo extraído difiere: $name" }
    }
    Write-Host "Verificados $($original.Count) archivos en $clean"
    Set-Location -LiteralPath $clean
    # The package cache and hash-checked model assets are the only dependencies
    # reused from the original tree. No original project, output or obj directory.
    if (!$InventoryOnly) {
        foreach ($folder in 'models/onnx','build/branding') {
            New-Item -ItemType Directory -Path $folder -Force | Out-Null
            $extensions = if ($folder -eq 'models/onnx') { '.onnx','.json','.spm' } else { '.png' }
            Get-ChildItem -LiteralPath (Join-Path $root $folder) -File |
                Where-Object Extension -in $extensions | Copy-Item -Destination $folder
        }
        & ./tools/models.ps1 -Offline
    }
    Invoke-QualaSdk restore Quala.slnx --locked-mode --source $env:NUGET_PACKAGES
    if (!$InventoryOnly) {
        Invoke-QualaSdk build Quala.slnx -c Release --no-restore -warnaserror
        Invoke-QualaSdk test Quala.Tests -c Release --no-build
        & ./tools/test-performance.ps1 -DotNet $sdk
        Invoke-QualaSdk build Quala.slnx -c Release --no-restore -warnaserror '-p:ProfessionalGemini=true'
        Invoke-QualaSdk test Quala.Tests -c Release --no-build '-p:ProfessionalGemini=true'
    }
    Test-QualaNestedInputs $work $original
} finally { Pop-Location }
Remove-QualaStaging $work -TestRun
