#requires -Version 7.4
# SPDX-License-Identifier: GPL-3.0-or-later
# Only run against trusted output from tools/build.ps1. Checksums detect changes,
# not the identity of the publisher.
param(
    [ValidateSet('All','Windows','Linux','MacOS')] [string]$Target = 'All',
    [ValidateSet('None','Window','Desktop')] [string]$Native = 'None',
    [switch]$X11,
    [switch]$ProfessionalGemini
)
$ErrorActionPreference = 'Stop'
. "$PSScriptRoot/packaging.ps1"

function Test-QualaArchitecture([string]$path, [string]$rid) {
    $stream = [IO.File]::OpenRead($path)
    try {
        $header = [byte[]]::new(64)
        $stream.ReadExactly($header,0,64)
        $hex = [Convert]::ToHexString($header)
        $valid = switch ($rid) {
            'win-x64' {
                $stream.Position = [BitConverter]::ToUInt32($header,60)
                $stream.ReadExactly($header,0,6)
                $hex.StartsWith('4D5A') -and [Convert]::ToHexString($header,0,6) -eq '504500006486'
            }
            'linux-x64' { $hex -match '^7F454C460201.{24}3E00' }
            'osx-arm64' { $hex.StartsWith('CFFAEDFE0C000001') }
        }
        if (!$valid) { throw "Arquitectura incorrecta en $path para $rid." }
    } finally { $stream.Dispose() }
}

function Invoke-QualaProbe([string]$exe, [string]$argument, [string]$marker) {
    $options = [Diagnostics.ProcessStartInfo]::new($exe)
    $options.ArgumentList.Add($argument)
    $options.UseShellExecute = $false
    $options.RedirectStandardOutput = $true
    $process = [Diagnostics.Process]::Start($options)
    try {
        $output = $process.StandardOutput.ReadToEndAsync()
        if (!$process.WaitForExit(60000)) {
            $process.Kill($true)
            $process.WaitForExit()
            throw "Tiempo agotado al ejecutar $argument."
        }
        if ($process.ExitCode -ne 0 -or ($marker -and $output.Result.Trim() -cne $marker)) {
            throw "No se completó $argument en el paquete extraído. Código $($process.ExitCode)."
        }
        Write-Host "Prueba superada en el paquete extraído ($argument)."
    } finally { $process.Dispose() }
}

$version = (Select-Xml -Path "$root/Directory.Build.props" -XPath '//Version').Node.InnerText
$profile = if ($ProfessionalGemini) { '-professional' } else { '' }
$folder = Join-Path $root "dist/releases/$version$profile"
$prefix = "Quala-$version$profile"
$files = [ordered]@{ Windows='win-x64.zip'; Linux='linux-x64.tar.gz'; MacOS='osx-arm64.tar.gz' }
$targets = if ($Target -eq 'All') { $files.Keys } else { $Target }
$names = @("$prefix-source.zip") + @(foreach ($os in $targets) { "$prefix-$($files[$os])" })
Test-QualaHashes "$folder/SHA256-$Target.txt" $names
$hostRid = [Runtime.InteropServices.RuntimeInformation]::RuntimeIdentifier
if ($X11 -and ($hostRid -ne 'linux-x64' -or $Native -ne 'Desktop')) {
    throw 'Usa -X11 con -Native Desktop en Linux x64.'
}
$probed = $false
foreach ($os in $targets) {
    $rid = $files[$os].Split('.')[0]
    $archive = Join-Path $folder "$prefix-$($files[$os])"
    $work = [IO.Directory]::CreateTempSubdirectory('quala-check-').FullName
    try {
        if ($os -eq 'Windows') {
            [IO.Compression.ZipFile]::ExtractToDirectory($archive, $work)
        } else {
            $gzip = [IO.Compression.GZipStream]::new([IO.File]::OpenRead($archive),[IO.Compression.CompressionMode]::Decompress)
            try { [System.Formats.Tar.TarFile]::ExtractToDirectory($gzip,$work,$false) }
            finally { $gzip.Dispose() }
        }
        $app = Join-Path $work "$prefix-$rid"
        if ($os -eq 'MacOS') {
            $bundle = Join-Path $work 'Quala.app/Contents'
            $app = Join-Path $bundle 'MacOS'
            foreach ($key in 'CFBundleVersion','CFBundleShortVersionString','CFBundleExecutable') {
                $expected = if ($key -eq 'CFBundleExecutable') { 'Quala' } else { $version }
                $value = (Select-Xml -Path "$bundle/Info.plist" -XPath "//key[.='$key']/following-sibling::*[1]").Node.InnerText
                if ($value -cne $expected) { throw "Valor de $key incorrecto." }
            }
            if (!(Test-Path -LiteralPath "$bundle/Resources/Quala.icns" -PathType Leaf)) { throw 'Falta el icono de Quala.app.' }
        }
        $exe = if ($os -eq 'Windows') { "$app/Quala.exe" } else { "$app/Quala" }
        $onnx = switch ($os) { Windows { 'onnxruntime.dll' } Linux { 'libonnxruntime.so' } MacOS { 'libonnxruntime.dylib' } }
        Test-QualaArchitecture $exe $rid
        Test-QualaArchitecture "$app/$onnx" $rid
        if (!$IsWindows -and $os -ne 'Windows' -and !([IO.File]::GetUnixFileMode($exe) -band [IO.UnixFileMode]::UserExecute)) {
            throw "Falta el permiso de ejecución de $rid."
        }
        foreach ($assembly in 'Quala','Quala.Core','Quala.Desktop') {
            if ([Reflection.AssemblyName]::GetAssemblyName("$app/$assembly.dll").Version.ToString(3) -ne $version) {
                throw "Versión de $assembly incorrecta."
            }
        }
        foreach ($doc in 'LICENSE','PRIVACY.md','CREDITOS.md','THIRD_PARTY_NOTICES.md','README.md','CONTRIBUTING.md','SECURITY.md','RELEASE.md','STORE.md') {
            if ((Get-FileHash -LiteralPath "$app/$doc").Hash -ne (Get-FileHash -LiteralPath "$root/$doc").Hash) {
                throw "Documento de distribución diferente de la revisión actual en $rid ($doc)."
            }
        }
        Write-Host "Paquete verificado para $rid ($version)."
        if ($Native -ne 'None' -and $hostRid -eq $rid) {
            $mode = $Native.ToLowerInvariant()
            Invoke-QualaProbe $exe '--self-test' ''
            Invoke-QualaProbe $exe "--test-$mode" "QUALA_NATIVE_OK $rid $mode $version"
            if ($X11) {
                & bash "$PSScriptRoot/test-x11.sh" $exe
                if ($LASTEXITCODE) { throw 'Falló la prueba de interacción X11.' }
            }
            $probed = $true
        }
    } finally { Remove-QualaStaging $work -TestRun }
}
if ($Native -ne 'None' -and !$probed) { throw "Falta un paquete nativo para $hostRid." }
