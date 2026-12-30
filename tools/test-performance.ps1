#requires -Version 7.4
# SPDX-License-Identifier: GPL-3.0-or-later
param([string]$Report, [string]$DotNet)
$ErrorActionPreference = 'Stop'

function Assert-QualaPerformance($measurement) {
    $required = 'startup','first','ocrSmall','repeat','ocrPage','translation','cached','unload'
    $samples = @{}
    foreach ($s in $measurement.Samples) {
        if ($s.Name -cnotin $required -or $samples.ContainsKey($s.Name) -or $s.Output -cnotmatch '^[0-9A-F]{64}$') {
            throw 'Muestra desconocida, repetida o sin huella válida.'
        }
        foreach ($field in 'AllocatedKiB','MedianMs','WorkingMiB','MeanCpuMs') {
            if ($s.$field -isnot [ValueType] -or $s.$field -is [bool] -or
                ![double]::IsFinite($s.$field) -or $s.$field -lt 0) { throw "Medida inválida en $($s.Name) ($field)." }
        }
        $samples[$s.Name] = $s
    }
    if ($samples.Count -ne $required.Count) { throw 'Faltan muestras del banco de rendimiento.' }
    if ($samples.ocrSmall.Output -cne $samples.repeat.Output -or
        $samples.translation.Output -cne $samples.cached.Output -or
        $samples.translation.Output -cne $samples.first.Output) { throw 'El texto cambió al reutilizar un resultado.' }

    # Allow for JIT and platform differences. A full frame copy, a vocabulary
    # loaded twice or a disabled cache should still be observable.
    $limits = @{ startup = 24576; ocrSmall = 256; ocrPage = 1024 }
    foreach ($name in $limits.Keys) {
        if ($samples[$name].AllocatedKiB -gt $limits[$name]) {
            throw "$name superó el límite de $($limits[$name]) KiB administrados por operación."
        }
    }
    if (2 * $samples.repeat.MedianMs -ge $samples.ocrSmall.MedianMs) { throw 'La reutilización de OCR perdió rendimiento.' }
    if (2 * $samples.cached.MedianMs -ge $samples.translation.MedianMs) { throw 'La caché de traducción perdió rendimiento.' }
    $samples.Values | Sort-Object Name | Format-Table Name,MedianMs,MeanCpuMs,AllocatedKiB,WorkingMiB | Out-Host
    Write-Host 'Comprobados los resultados, las asignaciones y la rapidez de las cachés.'
}

if ($Report) {
    $result = Get-Content -LiteralPath $Report -Raw | ConvertFrom-Json
} else {
    if (!$DotNet) {
        . "$PSScriptRoot/packaging.ps1"
        $DotNet = $sdk
    }
    $dll = Join-Path $PSScriptRoot 'Quala.Benchmarks/bin/Release/net10.0/Quala.Benchmarks.dll'
    $json = & $DotNet $dll
    if ($LASTEXITCODE) { throw "Falló el banco de rendimiento de Quala." }
    $result = ($json -join [Environment]::NewLine) | ConvertFrom-Json
}
Assert-QualaPerformance $result
