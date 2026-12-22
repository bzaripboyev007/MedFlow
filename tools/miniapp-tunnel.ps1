# Telegram Mini App'ni kompyuterdan sinash uchun vaqtinchalik HTTPS manzil (Cloudflare Tunnel).
#
# Ishlatish (PowerShell, D:\MedFlow papkasida):
#   1. Frontend ishlab tursin:  cd D:\MedFlow-Repo\frontend; npm run dev
#   2. Shu skript:              .\tools\miniapp-tunnel.ps1
#   3. Skript aytganidan keyin Visual Studio'da backendni qayta ishga tushiring (F5).
#   4. Telegram'da botni oching -> pastdagi "MedFlow" tugmasi.
#
# Tunnel manzili har safar yangi bo'ladi, shuning uchun skript uni har safar sozlamaga qayta yozadi.
# To'xtatish: shu oynada Ctrl+C. Tunnel yopilgach Mini App ochilmaydi (bu faqat sinov uchun).

param(
    [int]$FrontendPort = 5173
)

$ErrorActionPreference = 'Stop'

# O'rnatilgandan keyin ochiq turgan oynalar PATH ni yangilamaydi - standart papkadan ham qidiramiz
$cloudflared = (Get-Command cloudflared -ErrorAction SilentlyContinue).Source
if (-not $cloudflared) {
    $cloudflared = @("${env:ProgramFiles(x86)}\cloudflared\cloudflared.exe", "$env:ProgramFiles\cloudflared\cloudflared.exe") |
        Where-Object { Test-Path $_ } | Select-Object -First 1
}
if (-not $cloudflared) {
    Write-Host "cloudflared o'rnatilmagan. O'rnatish:  winget install --id Cloudflare.cloudflared" -ForegroundColor Yellow
    Write-Host "O'rnatgach PowerShell oynasini yopib, qayta oching." -ForegroundColor Yellow
    exit 1
}

$listening = Get-NetTCPConnection -State Listen -LocalPort $FrontendPort -ErrorAction SilentlyContinue
if (-not $listening) {
    Write-Host "Frontend $FrontendPort portda ishlamayapti. Avval: cd D:\MedFlow-Repo\frontend; npm run dev" -ForegroundColor Yellow
    exit 1
}

$log = Join-Path $env:TEMP "medflow-tunnel.log"
Remove-Item $log -ErrorAction SilentlyContinue

Write-Host "Tunnel ochilmoqda..." -ForegroundColor Cyan
$tunnel = Start-Process $cloudflared -ArgumentList @('tunnel', '--no-autoupdate', '--protocol', 'http2', '--url', "http://localhost:$FrontendPort") `
    -RedirectStandardError $log -NoNewWindow -PassThru

try {
    $url = $null
    for ($i = 0; $i -lt 60 -and -not $url; $i++) {
        Start-Sleep -Seconds 1
        if ($tunnel.HasExited) { break }
        $found = Select-String -Path $log -Pattern 'https://[a-z0-9-]+\.trycloudflare\.com' -ErrorAction SilentlyContinue | Select-Object -First 1
        if ($found) { $url = $found.Matches[0].Value }
    }

    if (-not $url) {
        Write-Host "Tunnel manzili olinmadi. Log: $log" -ForegroundColor Red
        exit 1
    }

    $miniAppUrl = "$url/tg"
    $project = Join-Path $PSScriptRoot '..\MedFlow\MedFlow.csproj'
    dotnet user-secrets set "Telegram:MiniAppUrl" $miniAppUrl --project $project | Out-Null

    Write-Host ""
    Write-Host "Mini App manzili: $miniAppUrl" -ForegroundColor Green
    Write-Host "Endi Visual Studio'da backendni to'xtatib, qayta F5 bosing (yangi manzil shunda botga yoziladi)." -ForegroundColor Green
    Write-Host "Keyin Telegram'da botni oching: pastdagi 'MedFlow' tugmasi yoki /start." -ForegroundColor Green
    Write-Host "To'xtatish uchun: Ctrl+C" -ForegroundColor DarkGray

    Wait-Process -Id $tunnel.Id
}
finally {
    if (-not $tunnel.HasExited) { Stop-Process -Id $tunnel.Id -ErrorAction SilentlyContinue }
    # Yopilgan tunnel manzili keyingi ishga tushishda botga yozilib qolmasin
    if ($miniAppUrl) {
        dotnet user-secrets remove "Telegram:MiniAppUrl" --project $project | Out-Null
        Write-Host "Tunnel yopildi, Mini App manzili sozlamadan olib tashlandi." -ForegroundColor DarkGray
    }
}
