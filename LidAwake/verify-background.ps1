param(
    [int]$Seconds = 30
)

$start = Get-Date
Write-Host "=== 后台心跳与防待机验证启动 ($($start.ToString('HH:mm:ss'))) ===" -ForegroundColor Cyan
Write-Host "现在请测试「合盖」或点击「暗屏挂机」，等待 $Seconds 秒后查看结果（也可随时 Ctrl+C 提前结算）..." -ForegroundColor Yellow

$ticks = 0
$maxGap = 0.0
$prev = $start

try {
    for ($i = 1; $i -le $Seconds; $i++) {
        Start-Sleep -Seconds 1
        $now = Get-Date
        $gap = ($now - $prev).TotalSeconds
        if ($gap -gt $maxGap) {
            $maxGap = $gap
        }
        $ticks++
        $prev = $now
        Write-Host ("[{0}] 心跳 #{1:D2} | 间隔 {2:F2}s" -f $now.ToString('HH:mm:ss'), $ticks, $gap)
    }
} finally {
    $end = Get-Date
    $standbyEvents = @(Get-WinEvent -FilterHashtable @{
        LogName      = 'System'
        ProviderName = 'Microsoft-Windows-Kernel-Power'
        Id           = 506
        StartTime    = $start
        EndTime      = $end
    } -ErrorAction SilentlyContinue)

    Write-Host "`n=== 验证结算报告 ===" -ForegroundColor Cyan
    Write-Host ("测试时段: {0} ~ {1}" -f $start.ToString('HH:mm:ss'), $end.ToString('HH:mm:ss'))
    Write-Host ("总心跳次数: {0}" -f $ticks)
    Write-Host ("最大心跳间隔 Max Δt: {0:F2}s" -f $maxGap)
    Write-Host ("期间进入 Modern Standby (ID 506) 次数: {0}" -f $standbyEvents.Count)

    if ($standbyEvents.Count -eq 0 -and $maxGap -lt 2.5) {
        Write-Host "结论: PASS — 后台与 Agent 全程零暂停，未进入 S0 待机。" -ForegroundColor Green
    } else {
        Write-Host "结论: FAIL — 检测到系统进入待机或心跳出现明显卡顿。" -ForegroundColor Red
        foreach ($ev in $standbyEvents) {
            Write-Host ("  -> {0}: {1}" -f $ev.TimeCreated.ToString('HH:mm:ss'), ($ev.Message -replace "`r`n"," "))
        }
    }
}
