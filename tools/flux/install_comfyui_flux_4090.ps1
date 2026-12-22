<#
.SYNOPSIS
    Installs ComfyUI Portable + FLUX.1 FP8 (dev or schnell) into C:\AI\ComfyUI for NVIDIA RTX 4090 (24GB VRAM).
.EXAMPLE
    .\tools\flux\install_comfyui_flux_4090.ps1
    .\tools\flux\install_comfyui_flux_4090.ps1 -Model schnell
#>
param(
    [ValidateSet("dev", "schnell")]
    [string]$Model = "dev",
    [string]$InstallRoot = "C:\AI\ComfyUI",
    [string]$Proxy = "http://127.0.0.1:17890"
)

$ErrorActionPreference = "Stop"

# 1. Check disk space on target drive
$driveLetter = (Split-Path -Qualifier $InstallRoot).TrimEnd(":")
$freeGb = [math]::Round((Get-PSDrive $driveLetter).Free / 1GB, 1)
Write-Host "[Flux4090] Target: $InstallRoot (Drive ${driveLetter}: ${freeGb} GB free)"
if ($freeGb -lt 30) {
    throw "Drive ${driveLetter}: needs at least 30 GB free (found ${freeGb} GB)."
}

# 2. Configure optional proxy
if (-not [string]::IsNullOrWhiteSpace($Proxy)) {
    $env:HTTP_PROXY = $Proxy
    $env:HTTPS_PROXY = $Proxy
    Write-Host "[Flux4090] Using proxy: $Proxy"
}

# 3. Verify RTX 4090 / CUDA GPU
nvidia-smi --query-gpu=name,memory.total --format=csv,noheader

New-Item -ItemType Directory -Force -Path $InstallRoot | Out-Null
$comfyInner = Join-Path $InstallRoot "ComfyUI_windows_portable"

if (-not (Test-Path $comfyInner)) {
    $archivePath = Join-Path $InstallRoot "ComfyUI_windows_portable_nvidia.7z"
    $releaseUrl = "https://github.com/comfyanonymous/ComfyUI/releases/latest/download/ComfyUI_windows_portable_nvidia.7z"
    Write-Host "[Flux4090] Downloading ComfyUI Portable (CUDA, ~1.92 GB) via proxy $Proxy..."
    curl.exe -x $Proxy -L --fail --retry 10 --retry-delay 5 --speed-limit 50000 --speed-time 30 -C - --progress-bar -o $archivePath $releaseUrl

    $7z = Get-Command 7z -ErrorAction SilentlyContinue
    if ($null -eq $7z) {
        Write-Host "[Flux4090] Installing 7zip via winget..."
        winget install --id 7zip.7zip -e --silent --accept-package-agreements --accept-source-agreements
        $7zExe = "C:\Program Files\7-Zip\7z.exe"
    } else {
        $7zExe = $7z.Source
    }
    Write-Host "[Flux4090] Extracting ComfyUI Portable..."
    & $7zExe x $archivePath "-o$InstallRoot" -y | Out-Null
    Remove-Item $archivePath -Force
}

$modelsRoot = Join-Path $comfyInner "ComfyUI\models"
$ckptDir = Join-Path $modelsRoot "checkpoints"
New-Item -ItemType Directory -Force -Path $ckptDir | Out-Null

# Use all-in-one FP8 checkpoint (includes UNET + CLIP-L + T5-XXL FP8 + VAE in one clean 17.25 GB file for RTX 4090)
if ($Model -eq "dev") {
    $ckptName = "flux1-dev-fp8.safetensors"
    $ckptUrl = "https://www.modelscope.cn/models/Comfy-Org/flux1-dev/resolve/master/flux1-dev-fp8.safetensors"
    $minBytes = 17000000000
} else {
    $ckptName = "flux1-schnell-fp8.safetensors"
    $ckptUrl = "https://www.modelscope.cn/models/Comfy-Org/flux1-schnell/resolve/master/flux1-schnell-fp8.safetensors"
    $minBytes = 17000000000
}

$ckptDest = Join-Path $ckptDir $ckptName
$needDownload = $true
if (Test-Path $ckptDest) {
    $existingLen = (Get-Item $ckptDest).Length
    if ($existingLen -ge $minBytes) {
        Write-Host "[Flux4090] Model already present and verified: $ckptDest ($existingLen bytes)"
        $needDownload = $false
    } else {
        Write-Host "[Flux4090] Found partial checkpoint ($existingLen bytes), resuming download..."
    }
}

if ($needDownload) {
    $aria2Cmd = Get-Command aria2c -ErrorAction SilentlyContinue
    if ($null -eq $aria2Cmd) {
        $wingetAria = Get-ChildItem -Path "$env:LOCALAPPDATA\Microsoft\WinGet\Packages\aria2.aria2*" -Filter "aria2c.exe" -Recurse -ErrorAction SilentlyContinue | Select-Object -First 1
        if ($null -ne $wingetAria) {
            $aria2Exe = $wingetAria.FullName
        } else {
            $aria2Exe = $null
        }
    } else {
        $aria2Exe = $aria2Cmd.Source
    }

    $downloaded = $false
    if ($null -ne $aria2Exe) {
        Write-Host "[Flux4090] Downloading $ckptName (~17.25 GB direct from ModelScope via aria2c 8x)..."
        & $aria2Exe --all-proxy="" --no-proxy="*" -x 8 -s 8 -k 4M --file-allocation=none -c --summary-interval=15 -d $ckptDir -o $ckptName $ckptUrl
        if ($LASTEXITCODE -eq 0 -and (Test-Path $ckptDest) -and (Get-Item $ckptDest).Length -ge $minBytes) {
            $downloaded = $true
        } else {
            Write-Host "[Flux4090] aria2c exited with $LASTEXITCODE, falling back to curl.exe..."
        }
    }

    if (-not $downloaded) {
        Write-Host "[Flux4090] Downloading $ckptName (~17.25 GB direct from ModelScope via curl.exe)..."
        curl.exe --noproxy "*" -L --fail --retry 10 --retry-delay 5 --speed-limit 500000 --speed-time 30 -C - --progress-bar -o $ckptDest $ckptUrl
        if ($LASTEXITCODE -ne 0) {
            throw "curl.exe failed to download $ckptName (exit code $LASTEXITCODE)."
        }
    }

    $finalLen = if (Test-Path $ckptDest) { (Get-Item $ckptDest).Length } else { 0 }
    if ($finalLen -lt $minBytes) {
        throw "Downloaded checkpoint $ckptDest is truncated ($finalLen bytes < $minBytes bytes)."
    }
    Write-Host "[Flux4090] Verified checkpoint size: $finalLen bytes"
}

# Create one-click local API server launcher
$runBat = Join-Path $InstallRoot "run_flux_server.bat"
@"
@echo off
cd /d "$comfyInner"
.\python_embeded\python.exe -s ComfyUI\main.py --windows-standalone-build --listen 127.0.0.1 --port 8188
"@ | Set-Content -Path $runBat -Encoding ASCII

Write-Host ""
Write-Host "=== RTX 4090 ComfyUI + FLUX.1 ($Model FP8) READY ==="
Write-Host "1. Start local server:  $runBat"
Write-Host "2. Batch generate art:  python tools\flux\generate_batch.py --model $ckptName"
