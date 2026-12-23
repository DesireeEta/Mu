param(
    [switch]$Formats,
    [string]$PublishDirectory = '.build\publish'
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
if (![IO.Path]::IsPathRooted($PublishDirectory)) {
    $PublishDirectory = Join-Path $root $PublishDirectory
}
$exe = (Resolve-Path -LiteralPath (Join-Path $PublishDirectory 'μ.exe')).Path
$run = Join-Path $root ('.build\checks\' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
$logs = (New-Item -ItemType Directory -Path "$run\.build").FullName
Write-Host "自检输出 $logs"

if ($Formats) {
    $samples = "$root\.build\格式验证"
    if (!(Test-Path -LiteralPath "$samples\音乐.wav")) {
        throw '请先从项目根目录执行 python tools/formats.py'
    }
    Copy-Item -LiteralPath $samples -Destination $logs -Recurse
}

function Invoke-PlayerCheck([string]$Option, [string]$Report, [string]$Expected) {
    $arguments = "--test-ui $Option".Trim()
    $process = Start-Process -FilePath $exe -ArgumentList $arguments -WindowStyle Hidden -WorkingDirectory $run -PassThru
    if (!$process.WaitForExit(90000)) {
        $process.Kill()
        throw "$arguments 超时"
    }
    # 播放器捕获异常后可能正常退出，须同时检查异常记录和本阶段的通过标志。
    $result = Get-Content -LiteralPath "$logs\result.txt" -Encoding UTF8 -Raw
    if ($result.Trim() -ne '通过') { throw "$arguments 失败。$result" }
    $last = Get-Content -LiteralPath "$logs\$Report" -Encoding UTF8 -Tail 1
    if ($process.ExitCode -ne 0 -or $last -ne $Expected) {
        throw "$arguments 未通过，请检查 $logs\$Report"
    }
    Write-Host "$arguments 通过"
}

Invoke-PlayerCheck ''                      'result.txt'     '通过'
Invoke-PlayerCheck '--restore-test'        'restart.txt'    '通过'
Invoke-PlayerCheck '--order-test'          'order.txt'      '通过'
Invoke-PlayerCheck '--appearance-test'     'appearance.log' '外观测试通过'
Invoke-PlayerCheck '--appearance-restore'  'appearance.log' '外观重启通过'
Invoke-PlayerCheck '--scan-test'           'scan.log'       '扫描和托盘通过'
Invoke-PlayerCheck '--scan-restore'        'scan.log'       '扫描重启通过'

Invoke-PlayerCheck '--layout-test'         'layout.log'     '布局检查通过'

if ($Formats) {
    Write-Host '请在 checks.log 核对各格式的播放进度和时长'
    Select-String -LiteralPath "$logs\checks.log" -Pattern '格式验证' -Encoding UTF8 | ForEach-Object { $_.Line }
}
