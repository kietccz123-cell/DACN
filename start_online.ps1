[Console]::OutputEncoding = [System.Text.Encoding]::UTF8
Clear-Host
Write-Host "================================================================" -ForegroundColor Cyan
Write-Host "   ĐANG TẠO LINK WEBSITE ONLINE (CLOUDFLARE TUNNEL)..." -ForegroundColor Cyan
Write-Host "   Vui lòng đợi khoảng 3 - 5 giây..." -ForegroundColor Yellow
Write-Host "================================================================" -ForegroundColor Cyan

$cloudflaredPath = "$env:USERPROFILE\Downloads\cloudflared.exe"
$outLog = "$env:TEMP\cf_out.log"
$errLog = "$env:TEMP\cf_err.log"

if (!(Test-Path $cloudflaredPath)) {
    Write-Host "Đang tải cloudflared.exe..." -ForegroundColor Yellow
    Invoke-WebRequest -Uri "https://github.com/cloudflare/cloudflared/releases/latest/download/cloudflared-windows-amd64.exe" -OutFile $cloudflaredPath
}

Remove-Item $outLog, $errLog -Force -ErrorAction SilentlyContinue

$proc = Start-Process -FilePath $cloudflaredPath -ArgumentList "tunnel --url http://localhost:5194" -RedirectStandardOutput $outLog -RedirectStandardError $errLog -NoNewWindow -PassThru

$foundUrl = $null
for ($i = 0; $i -lt 30; $i++) {
    Start-Sleep -Seconds 1
    $combined = ""
    if (Test-Path $errLog) { $combined += (Get-Content $errLog -Raw -ErrorAction SilentlyContinue) }
    if (Test-Path $outLog) { $combined += (Get-Content $outLog -Raw -ErrorAction SilentlyContinue) }

    if ($combined -match "(https://[a-zA-Z0-9-]+\.trycloudflare\.com)") {
        $foundUrl = $matches[1]
        break
    }
}

if ($foundUrl) {
    Set-Clipboard -Value $foundUrl -ErrorAction SilentlyContinue
    Clear-Host
    Write-Host "================================================================" -ForegroundColor Green
    Write-Host "   THÀNH CÔNG! ĐƯỜNG LINK WEBSITE CỦA BẠN LÀ:" -ForegroundColor Green
    Write-Host ""
    Write-Host "   👉  $foundUrl" -ForegroundColor Yellow
    Write-Host ""
    Write-Host "   [v] Đã tự động COPY link vào bộ nhớ tạm (chỉ việc Ctrl+V)" -ForegroundColor Cyan
    Write-Host "   [v] Đang tự động mở trang web trên trình duyệt..." -ForegroundColor Cyan
    Write-Host "================================================================" -ForegroundColor Green
    Write-Host ""
    Write-Host "LƯU Ý: Giữ nguyên cửa sổ này (đừng tắt) trong suốt lúc Demo nhé!" -ForegroundColor White
    Start-Sleep -Seconds 2
    Start-Process $foundUrl
    Wait-Process -Id $proc.Id
} else {
    Write-Host "Không lấy được link tự động. Chi tiết log:" -ForegroundColor Red
    if (Test-Path $errLog) { Get-Content $errLog }
    Read-Host "Nhấn Enter để thoát"
}
