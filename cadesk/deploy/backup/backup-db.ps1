<#
.SYNOPSIS
    Automated PostgreSQL & DataProtection /keys Encrypted Backup Script for Windows / PowerShell.
#>
[CmdletBinding()]
param(
    [string]$DbHost = $env:DB_HOST,
    [int]$DbPort = 5432,
    [string]$DbName = $env:DB_NAME,
    [string]$DbUser = $env:DB_USER,
    [string]$BackupDir = ".\backups",
    [string]$KeysDir = $env:BACKUP_KEYS_DIR,
    [string]$EncryptionKey = $env:BACKUP_ENCRYPTION_KEY,
    [string]$KeysEncryptionKey = $env:BACKUP_KEYS_ENCRYPTION_KEY
)

$ErrorActionPreference = "Stop"

if (-not $DbHost) { $DbHost = "localhost" }
if (-not $DbName) { $DbName = "cadesk" }
if (-not $DbUser) { $DbUser = "cadesk_owner" }
if (-not $EncryptionKey) { throw "BACKUP_ENCRYPTION_KEY must be set." }
if ($KeysDir -and -not $KeysEncryptionKey) { throw "BACKUP_KEYS_ENCRYPTION_KEY (second passphrase) must be set when backing up keys." }
if ($KeysDir -and $KeysEncryptionKey -eq $EncryptionKey) { throw "BACKUP_KEYS_ENCRYPTION_KEY must differ from BACKUP_ENCRYPTION_KEY." }

$timestamp = (Get-Date).ToUniversalTime().ToString("yyyyMMdd_HHmmssZ")
$dailyDir = Join-Path $BackupDir "daily"
$weeklyDir = Join-Path $BackupDir "weekly"
$monthlyDir = Join-Path $BackupDir "monthly"
New-Item -ItemType Directory -Force -Path $dailyDir, $weeklyDir, $monthlyDir | Out-Null

$dayOfWeek = (Get-Date).DayOfWeek
$dayOfMonth = (Get-Date).Day

function Protect-Artifact([string]$SourceFile, [string]$OutPrefix, [string]$OutExt, [string]$Passphrase) {
    $encFile = Join-Path $dailyDir "$($OutPrefix)_$timestamp.$OutExt.enc"
    $shaFile = Join-Path $dailyDir "$($OutPrefix)_$timestamp.sha256"
    & openssl enc -aes-256-cbc -salt -pbkdf2 -iter 100000 -in $SourceFile -out $encFile -pass "pass:$Passphrase"
    if ($LASTEXITCODE -ne 0) { throw "OpenSSL encryption failed for $SourceFile" }
    Remove-Item -Force $SourceFile

    $hash = (Get-FileHash -Algorithm SHA256 $encFile).Hash.ToLower()
    "$hash  $(Split-Path $encFile -Leaf)" | Out-File -Encoding utf8 -FilePath $shaFile

    if ($dayOfWeek -eq [DayOfWeek]::Sunday) {
        Copy-Item $encFile, $shaFile -Destination $weeklyDir -Force
    }
    if ($dayOfMonth -eq 1) {
        Copy-Item $encFile, $shaFile -Destination $monthlyDir -Force
    }
    return $encFile
}

$rawDump = Join-Path $env:TEMP "$($DbName)_$timestamp.dump"
Write-Host "Starting CaDesk Encrypted Backup (PowerShell): $timestamp" -ForegroundColor Cyan

& pg_dump -h $DbHost -p $DbPort -U $DbUser -d $DbName --format=custom --no-owner --no-privileges --file=$rawDump
if ($LASTEXITCODE -ne 0) { throw "pg_dump failed with exit code $LASTEXITCODE" }

$dbEnc = Protect-Artifact -SourceFile $rawDump -OutPrefix $DbName -OutExt "dump" -Passphrase $EncryptionKey
Write-Host "DB backup encrypted: $dbEnc" -ForegroundColor Green

if ($KeysDir -and (Test-Path $KeysDir)) {
    $keysZip = Join-Path $env:TEMP "dpkeys_$timestamp.zip"
    Compress-Archive -Path (Join-Path $KeysDir "*") -DestinationPath $keysZip -Force
    $keysEnc = Protect-Artifact -SourceFile $keysZip -OutPrefix "dpkeys" -OutExt "zip" -Passphrase $KeysEncryptionKey
    Write-Host "DP keys archive encrypted with second passphrase: $keysEnc" -ForegroundColor Green
}

Get-ChildItem -Path $dailyDir -Include "*.enc","*.sha256" -Recurse | Where-Object { $_.CreationTimeUtc -lt (Get-Date).AddDays(-7) } | Remove-Item -Force
