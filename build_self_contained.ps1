# Build Self-Contained Release for Glance Browser & GlanceSetup
Stop-Process -Name Glance,GlanceSetup -Force -ErrorAction SilentlyContinue
Start-Sleep -Milliseconds 500

Write-Host "=========================================" -ForegroundColor Cyan
Write-Host "1. Publishing Self-Contained Glance..." -ForegroundColor Yellow
Write-Host "=========================================" -ForegroundColor Cyan

if (Test-Path "build/publish/Glance") {
    Remove-Item -Recurse -Force "build/publish/Glance"
}

dotnet publish src/Glance/Glance.csproj -c Release -r win-x64 --self-contained true -p:PublishTrimmed=false -o build/publish/Glance
if ($LASTEXITCODE -ne 0) { Write-Error "Glance publish failed"; exit 1 }

Copy-Item icon.ico build/publish/Glance/icon.ico -Force

Write-Host "=========================================" -ForegroundColor Cyan
Write-Host "2. Creating Payload Archive..." -ForegroundColor Yellow
Write-Host "=========================================" -ForegroundColor Cyan

if (Test-Path "src/GlanceInstaller/payload.zip") {
    Remove-Item -Force "src/GlanceInstaller/payload.zip"
}

Add-Type -AssemblyName System.IO.Compression.FileSystem
[System.IO.Compression.ZipFile]::CreateFromDirectory(
    (Resolve-Path "build/publish/Glance").Path,
    "$PWD/src/GlanceInstaller/payload.zip",
    [System.IO.Compression.CompressionLevel]::Optimal,
    $false
)

$zipSize = (Get-Item "src/GlanceInstaller/payload.zip").Length / 1MB
Write-Host "Payload archive created: $([math]::Round($zipSize, 2)) MB" -ForegroundColor Green

Write-Host "=========================================" -ForegroundColor Cyan
Write-Host "3. Publishing Self-Contained Single-File Installer..." -ForegroundColor Yellow
Write-Host "=========================================" -ForegroundColor Cyan

if (Test-Path "build/installer") {
    Remove-Item -Recurse -Force "build/installer"
}

dotnet publish src/GlanceInstaller/GlanceInstaller.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o build/installer
if ($LASTEXITCODE -ne 0) { Write-Error "GlanceInstaller publish failed"; exit 1 }

Write-Host "=========================================" -ForegroundColor Cyan
Write-Host "4. Signing Binaries with Code Signing Certificate..." -ForegroundColor Yellow
Write-Host "=========================================" -ForegroundColor Cyan

try {
    $cert = Get-ChildItem Cert:\CurrentUser\My -CodeSigningCert -ErrorAction SilentlyContinue | Where-Object { $_.Subject -like "*Islom Sadriddinov*" } | Select-Object -First 1
    if (-not $cert) {
        $cert = New-SelfSignedCertificate -Type CodeSigningCert -Subject "CN=Islom Sadriddinov Farhod O'g'li" -CertStoreLocation Cert:\CurrentUser\My -ErrorAction SilentlyContinue
    }
    if ($cert) {
        Set-AuthenticodeSignature -FilePath "build/installer/GlanceSetup.exe" -Certificate $cert -ErrorAction SilentlyContinue | Out-Null
        Set-AuthenticodeSignature -FilePath "build/publish/Glance/Glance.exe" -Certificate $cert -ErrorAction SilentlyContinue | Out-Null
        Write-Host "Signed binaries with Authenticode Certificate: $($cert.Subject)" -ForegroundColor Green
    }
} catch {
    Write-Host "Code signing note: $($_.Exception.Message)" -ForegroundColor Gray
}

$setupSize = (Get-Item "build/installer/GlanceSetup.exe").Length / 1MB
Write-Host "=========================================" -ForegroundColor Green
Write-Host "SUCCESS! GlanceSetup.exe created: $([math]::Round($setupSize, 2)) MB" -ForegroundColor Green
Write-Host "Output: $(Resolve-Path 'build/installer/GlanceSetup.exe')" -ForegroundColor Green
Write-Host "=========================================" -ForegroundColor Green
