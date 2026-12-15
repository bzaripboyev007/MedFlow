<#
  MedFlow bazasining kunlik zaxira nusxasi (pg_dump).

  Ishlatish:   powershell -ExecutionPolicy Bypass -File backup-db.ps1
  Sozlamalar (muhit o'zgaruvchilari, hammasi ixtiyoriy):
    MEDFLOW_BACKUP_DIR   - nusxalar papkasi          (standart: D:\MedFlowBackups)
    MEDFLOW_DB_HOST      - standart: localhost
    MEDFLOW_DB_PORT      - standart: 5432
    MEDFLOW_DB_NAME      - standart: medflow_dev   (ishlab chiqarishda: medflow)
    MEDFLOW_DB_USER      - standart: medflow
    MEDFLOW_KEEP_DAYS    - necha kunlik nusxa saqlanadi (standart: 14)
    PGPASSWORD           - parol. Yo'q bo'lsa pgpass.conf ishlatiladi (%APPDATA%\postgresql\pgpass.conf) - tavsiya etiladi.
  Parol skript ichida yozilmaydi va logga chiqmaydi.
#>
$ErrorActionPreference = 'Stop'

function Get-Setting($name, $default) { $v = [Environment]::GetEnvironmentVariable($name); if ([string]::IsNullOrWhiteSpace($v)) { $default } else { $v } }

$dir      = Get-Setting 'MEDFLOW_BACKUP_DIR' 'D:\MedFlowBackups'
$dbHost   = Get-Setting 'MEDFLOW_DB_HOST' 'localhost'
$dbPort   = Get-Setting 'MEDFLOW_DB_PORT' '5432'
$dbName   = Get-Setting 'MEDFLOW_DB_NAME' 'medflow_dev'
$dbUser   = Get-Setting 'MEDFLOW_DB_USER' 'medflow'
$keepDays = [int](Get-Setting 'MEDFLOW_KEEP_DAYS' '14')

# pg_dump: PATH'da bo'lmasa PostgreSQL o'rnatilgan papkalardan qidiramiz
$pgDump = (Get-Command pg_dump -ErrorAction SilentlyContinue).Source
if (-not $pgDump) {
    $pgDump = Get-ChildItem 'C:\Program Files\PostgreSQL\*\bin\pg_dump.exe' -ErrorAction SilentlyContinue |
        Sort-Object FullName -Descending | Select-Object -First 1 -ExpandProperty FullName
}
if (-not $pgDump) { throw "pg_dump topilmadi. PostgreSQL bin papkasini PATH ga qo'shing." }

New-Item -ItemType Directory -Force -Path $dir | Out-Null
$stamp = Get-Date -Format 'yyyyMMdd_HHmmss'
$file  = Join-Path $dir "$dbName`_$stamp.dump"
$log   = Join-Path $dir 'backup.log'

function Write-Log($msg) { "$(Get-Date -Format 'yyyy-MM-dd HH:mm:ss')  $msg" | Tee-Object -FilePath $log -Append }

Write-Log "Boshlandi: $dbName -> $file"
# -Fc: siqilgan "custom" format (pg_restore bilan tiklanadi); --no-password: parol so'ramasin (pgpass/PGPASSWORD)
& $pgDump -h $dbHost -p $dbPort -U $dbUser -d $dbName -Fc --no-password -f $file
if ($LASTEXITCODE -ne 0) {
    if (Test-Path $file) { Remove-Item $file -Force }
    Write-Log "XATO: pg_dump $LASTEXITCODE kod bilan tugadi."
    exit 1
}

# Bo'sh/buzilgan fayl "muvaffaqiyatli" deb hisoblanmasin
if ((Get-Item $file).Length -lt 1024) {
    Remove-Item $file -Force
    Write-Log "XATO: zaxira fayli juda kichik, o'chirildi."
    exit 1
}

# Faqat shu bazaning eski nusxalarini tozalaymiz
Get-ChildItem $dir -Filter "$dbName`_*.dump" |
    Where-Object { $_.LastWriteTime -lt (Get-Date).AddDays(-$keepDays) } |
    ForEach-Object { Remove-Item $_.FullName -Force; Write-Log "Eskirgan nusxa o'chirildi: $($_.Name)" }

$mb = [math]::Round((Get-Item $file).Length / 1MB, 2)
Write-Log "Tayyor: $mb MB"
