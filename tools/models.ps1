# SPDX-License-Identifier: GPL-3.0-or-later
param([switch]$Offline)
$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'
$folder = Join-Path (Split-Path -Parent $PSScriptRoot) 'models\onnx'
New-Item -ItemType Directory -Path $folder -Force | Out-Null
$ocr = 'https://huggingface.co/reyrodrigues/PP-OCRv5-Mobile-EN-ONNX/resolve/2e5985d6d1bed5ba6386deb0dbef315dba4a4395'
$mt = 'https://huggingface.co/Xenova/opus-mt-en-es/resolve/4b002a4c7edd54a7ced58877258b87f7efd3f892'
function Get-QualaModel([string]$url, [string]$sha256) {
    $name = $url.Split('/')[-1]
    $target = Join-Path $folder $name
    if ((Test-Path -LiteralPath $target) -and (Get-FileHash -LiteralPath $target).Hash -eq $sha256) { return }
    if ($Offline) { throw "Falta el modelo o su huella es incorrecta. Ejecuta tools/models.ps1 con conexión para recuperar $name." }
    Write-Host "Descargando $name"
    $temp = "$target.part"
    Invoke-WebRequest -Uri $url -OutFile $temp -TimeoutSec 240
    if ((Get-FileHash -LiteralPath $temp).Hash -ne $sha256) { throw "Archivo inesperado $name" }
    Move-Item -LiteralPath $temp -Destination $target -Force
}
Get-QualaModel "$ocr/ch_PP-OCRv5_det_mobile.onnx" '4D97C44A20D30A81AAD087D6A396B08F786C4635742AFC391F6621F5C6AE78AE'
Get-QualaModel "$ocr/en_PP-OCRv5_rec_mobile.onnx" 'C3461ADD59BB4323ECBA96A492AB75E06DDA42467C9E3D0C18DB5D1D21924BE8'
Get-QualaModel "$mt/config.json" '499EAE1F97EEBA63172FC884F92FD727AE803B7CEB79C0F653AA4B011152AF2F'
Get-QualaModel "$mt/source.spm" '4DD547C24816A335E7B0B2E63376A8F1B3CBFC671EDA5AB808DD44FDADAA8791'
Get-QualaModel "$mt/vocab.json" 'B074B4CCA0036ADE5A39EA97FAABD534E1015482C480FC2CB02C6481983EB163'
Get-QualaModel "$mt/onnx/encoder_model_quantized.onnx" '03434EDD1147E6C49E22066E9DC5888235E99CC35A6711D1C4EA5B06455D5DA9'
Get-QualaModel "$mt/onnx/decoder_model_merged_quantized.onnx" '58EE5DDD6E22D1693D8722B90C1486AFB93700A4376CF28FD74175052AD530AE'

# Unmodified official attribution, separate from GPL sources and the model files.
$branding = Join-Path (Split-Path -Parent $PSScriptRoot) 'build/branding'
$badges = @(
    @{ File='google-translate.png'; Source='white-regular'; Hash='1FDFD41D1528F726E6A3198DFAF49C2BE19F770D4E3DA9ED83BB8C50652602FC' }
    @{ File='google-color-short.png'; Source='color-short'; Hash='E6EA592AA05BB4AF335B1E42B91BB20586B39B9BDEF512BB5F0A10F0FF864C63' }
    @{ File='google-white-short.png'; Source='white-short'; Hash='82C2B7AD57DE43DE1D37CDDF80BB74D8518A40B5609636839693F465C6570E5B' }
)
$missing = @($badges | Where-Object {
    $path = Join-Path $branding $_.File
    !(Test-Path -LiteralPath $path) -or (Get-FileHash -LiteralPath $path).Hash -ne $_.Hash
})
if (!$missing.Count) { return }
$zip = Join-Path (Split-Path -Parent $PSScriptRoot) 'build/google-translate-attribution.zip'
$zipHash = '1CF5975466881127A227D4C0510518A83542EACFF57D0AC5240430263035EE1B'
New-Item -ItemType Directory -Force -Path $branding | Out-Null
if (!(Test-Path -LiteralPath $zip) -or (Get-FileHash -LiteralPath $zip).Hash -ne $zipHash) {
    if ($Offline) { throw 'Falta la atribución de Google Translate. Ejecuta tools/models.ps1 con conexión.' }
    Invoke-WebRequest 'https://docs.cloud.google.com/static/translate/images/google-translate-attribution.zip' -OutFile $zip -TimeoutSec 60
}
if ((Get-FileHash -LiteralPath $zip).Hash -ne $zipHash) { throw 'Ha cambiado el archivo de atribución de Google Translate.' }
$archive = [IO.Compression.ZipFile]::OpenRead($zip)
try {
    foreach ($item in $missing) {
        $path = Join-Path $branding $item.File
        $entry = $archive.GetEntry("png/$($item.Source)@2x.png")
        [IO.Compression.ZipFileExtensions]::ExtractToFile($entry, $path, $true)
        if ((Get-FileHash -LiteralPath $path).Hash -ne $item.Hash) { throw 'Insignia de Google Translate inesperada.' }
    }
} finally { $archive.Dispose() }
