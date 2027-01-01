#requires -Version 7.4
# SPDX-License-Identifier: GPL-3.0-or-later
$root = Split-Path -Parent $PSScriptRoot
$sdk = Join-Path $root $(if ($IsWindows) { 'build/dotnet10/dotnet.exe' } else { 'build/dotnet10/dotnet' })
if (Test-Path -LiteralPath $sdk) { $env:DOTNET_ROOT = Split-Path -Parent $sdk } else { $sdk = 'dotnet' }
$env:DOTNET_CLI_HOME = Join-Path $root 'build/cli'
if ([string]::IsNullOrWhiteSpace($env:NUGET_PACKAGES)) {
    $env:NUGET_PACKAGES = Join-Path $root 'build/packages'
} elseif (![IO.Path]::IsPathFullyQualified($env:NUGET_PACKAGES)) {
    throw 'NUGET_PACKAGES debe apuntar a una ruta absoluta.'
}
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
$env:DOTNET_NOLOGO = '1'
$env:DOTNET_CLI_WORKLOAD_UPDATE_NOTIFY_DISABLE = 'true'

function Test-QualaHashes([string]$manifest, [string[]]$expected) {
    $missing = [Collections.Generic.HashSet[string]]::new($expected, [StringComparer]::Ordinal)
    foreach ($line in Get-Content -LiteralPath $manifest -ErrorAction Stop) {
        if ($line -notmatch '^([0-9a-f]{64})  ([a-z0-9_.-]+)$' -or !$missing.Remove($Matches[2])) {
            throw 'Entrada de suma no válida, inesperada o duplicada.'
        }
        $file = Join-Path (Split-Path -Parent $manifest) $Matches[2]
        if ((Get-FileHash -Algorithm SHA256 -LiteralPath $file -ErrorAction Stop).Hash -ne $Matches[1]) {
            throw "La suma SHA-256 no coincide en $file."
        }
    }
    if ($missing.Count) { throw "Faltan sumas SHA-256 para $($missing -join ', ')." }
}

function Invoke-QualaSdk {
    & $sdk @args --disable-build-servers -m:1
    if ($LASTEXITCODE) { throw "Falló dotnet $($args[0]) con código $LASTEXITCODE." }
}

function Remove-QualaStaging([string]$path, [switch]$TestRun) {
    $parent = if ($TestRun) { [IO.Path]::GetTempPath() } else { Join-Path $root 'build' }
    $pattern = if ($TestRun) { '^quala-check-[a-zA-Z0-9.]+$' } else { '^p-[a-f0-9]{10}$' }
    $folder = Get-Item -LiteralPath $path -Force -ErrorAction Stop
    $relative = [IO.Path]::GetRelativePath((Resolve-Path -LiteralPath $parent).ProviderPath, $folder.FullName)
    if (!$folder.PSIsContainer -or $folder.LinkType -or ($folder.Attributes -band [IO.FileAttributes]::ReparsePoint) -or
        $relative -cnotmatch $pattern) { throw "Carpeta temporal inesperada: $path" }
    Remove-Item -LiteralPath $folder.FullName -Force -Recurse
}

# Zip entries must be ordinary, portable files under the source root. Check
# each component: a regular file inside a linked directory can escape the tree.
function Resolve-QualaSource([string]$path) {
    $base = $PWD.ProviderPath
    $full = [IO.Path]::GetFullPath($path, $base)
    $name = [IO.Path]::GetRelativePath($base, $full).Replace('\','/')
    if ([IO.Path]::IsPathRooted($name) -or $name -match '(^|/)\.\.?(/|$)|:|[\x00-\x1f]' -or
        $name -match '^models/|(^|/)(bin|obj|build|dist|legacy|TestResults|screenshots|secrets?|\.git|\.vs|\.vscode|\.idea|\.venv)(/|$)' -or
        $name -match '(^|/)(\.env($|\.)|settings\.json|appearance\.json|cloud-cache\.bin|[^/]*-usage\.json|secrets?\.|credentials\.|appsettings\.Development\.)' -or
        $name -match '\.(pfx|p12|pem|key|pubxml|user|suo|log|part|tmp|db|sqlite|pdb|dll|exe|onnx)$') {
        throw "Ruta no permitida en el paquete de fuentes: $name"
    }
    $current = $base
    foreach ($part in $name.Split('/')) {
        $current = Join-Path $current $part
        $item = Get-Item -Force -LiteralPath $current -ErrorAction Stop
        if ($item.LinkType -or ($item.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
            throw "Enlace no permitido en el paquete de fuentes: $name"
        }
    }
    if ($item.PSIsContainer -or $item.Length -gt 5MB) { throw "Revisar archivo de fuentes $name" }
    return $name
}

function Get-QualaProjectInputs([string]$project, [bool]$professional) {
    $kinds = 'Compile,AvaloniaXaml,AvaloniaResource,EmbeddedResource,Resource,Page,AdditionalFiles,Content,None,ProjectReference'
    $properties = 'ApplicationManifest,ApplicationIcon,NuGetPackageRoot,MSBuildStartupDirectory,MSBuildProjectDirectory'
    $json = & $sdk msbuild $project -nologo -nr:false -m:1 -p:Configuration=Release "-p:ProfessionalGemini=$professional" `
        "-getItem:$kinds" "-getProperty:$properties"
    if ($LASTEXITCODE) { throw "No se pudo evaluar $project. $json" }
    $data = ($json -join [Environment]::NewLine) | ConvertFrom-Json -AsHashtable
    if (!$data.Items.Compile.Count) { throw "No se encontraron archivos de compilación en $project." }
    # PowerShell may retain /var while MSBuild reports /private/var on macOS.
    # Relativize in MSBuild's own coordinates, then validate each path again
    # from the working directory in Resolve-QualaSource, including link checks.
    $startup = $data.Properties.MSBuildStartupDirectory
    foreach ($pair in $data.Items.GetEnumerator()) {
        $kind = $pair.Key
        foreach ($item in $pair.Value) {
            # None includes arbitrary working files, even when ignored by Git.
            if ($kind -eq 'None' -and $item.CopyToOutputDirectory -notin 'Always','PreserveNewest','IfDifferent' -and
                $item.CopyToPublishDirectory -notin 'Always','PreserveNewest','IfDifferent') { continue }
            $path = $item.FullPath
            # NuGet may contribute its own test host and adapter binaries.
            $package = [IO.Path]::GetRelativePath($data.Properties.NuGetPackageRoot, $path).Replace('\','/')
            if (!$package.StartsWith('../') -and ![IO.Path]::IsPathRooted($package)) { continue }
            $name = [IO.Path]::GetRelativePath($startup, $path).Replace('\','/')
            # Rehydrated and hash-checked by models.ps1, separate from sources.
            if ($kind -eq 'Content' -and $name -match '^(models/onnx/[^/]+\.(onnx|json|spm)|build/branding/google-[^/]+\.png)$') { continue }
            $name
        }
    }
    foreach ($key in 'ApplicationManifest','ApplicationIcon') {
        if ($data.Properties[$key]) {
            $file = [IO.Path]::GetFullPath($data.Properties[$key], $data.Properties.MSBuildProjectDirectory)
            [IO.Path]::GetRelativePath($startup, $file)
        }
    }
}

function Get-QualaSourceInputs([bool]$professional) {
    # Explicit non-project inputs keep a release rebuildable without .git.
    '.gitignore','.gitattributes','.github/workflows/check.yml','global.json','Directory.Build.props',
        '.github/ISSUE_TEMPLATE.md','.github/PULL_REQUEST_TEMPLATE.md','CONTRIBUTING.md','SECURITY.md','RELEASE.md',
        'Quala.slnx','LICENSE','README.md','CREDITOS.md','PRIVACY.md','THIRD_PARTY_NOTICES.md',
        'tools/build.ps1','tools/models.ps1','tools/packaging.ps1','tools/test-packaging.ps1','tools/store.ps1',
        'Quala.Windows/Store/AppxManifest.xml','Quala.Windows/Store/Hero.png','STORE.md',
        'tools/test-performance.ps1','tools/test-release.ps1','tools/test-x11.sh','Quala.MacOS/Info.plist'
    foreach ($optional in 'Directory.Build.targets','Directory.Packages.props') {
        if (Test-Path -LiteralPath $optional) { $optional }
    }
    Get-ChildItem -LiteralPath licenses -File -Filter '*.txt' | ForEach-Object { $_.FullName }
    foreach ($node in (Select-Xml -Path Quala.slnx -XPath '//Project').Node) {
        $project = Resolve-QualaSource $node.Path
        $project
        Join-Path (Split-Path -Parent $project) 'packages.lock.json'
        Get-QualaProjectInputs $project $professional
    }
}

function New-QualaSources([string]$archive, [switch]$ProfessionalGemini) {
    $files = [Collections.Generic.SortedDictionary[string,string]]::new([StringComparer]::OrdinalIgnoreCase)
    foreach ($inputPath in Get-QualaSourceInputs $ProfessionalGemini.IsPresent) {
        $name = Resolve-QualaSource $inputPath
        if ($files.ContainsKey($name) -and $files[$name] -cne $name) { throw "Colisión de rutas: $name" }
        $files[$name] = $name
    }
    $zip = [IO.Compression.ZipFile]::Open($archive, [IO.Compression.ZipArchiveMode]::Create)
    try {
        foreach ($name in $files.Values) {
            $full = Join-Path $PWD $name
            [IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip, $full, "Quala-$version/$name") | Out-Null
        }
    } finally { $zip.Dispose() }
}
