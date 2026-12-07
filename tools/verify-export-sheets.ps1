﻿﻿﻿﻿﻿﻿﻿$ErrorActionPreference = 'Stop'
$base = 'http://localhost:5000'
$b = @{ email = 'tenantadmin@system.local'; password = 'admin123' } | ConvertTo-Json
$l = Invoke-RestMethod -Uri "$base/api/auth/login" -Method Post -ContentType 'application/json' -Body $b
$h = @{ Authorization = "Bearer $($l.data.token)" }

$d = (Invoke-RestMethod -Uri "$base/api/templates/5" -Headers $h).data
Write-Host "SQL: $($d.sqlContent)"
Write-Host "参数: $((($d.parameters | ForEach-Object { $_.paramName }) -join ', '))"

$params = @($d.parameters | ForEach-Object {
    @{
        paramName = $_.paramName; paramType = $_.paramType; sourceType = $_.sourceType
        defaultValue = $_.defaultValue; fixedValue = $_.fixedValue
        isRequired = $_.isRequired; description = $_.description
    }
})

$cfg = @{
    sheets = @(
        @{
            name = '区域汇总'; title = '区域销售汇总表'
            showTitle = $true; showSubTitle = $true
            subTitleTemplate = '统计时间：{param.StartDate} 至 {param.EndDate}'
            footers = @('制表人：{user}', '数据截止：{meta.max_date}')
            metaSql = 'SELECT MAX(order_date) AS max_date FROM sales_orders'
            freezeHeader = $true; alternatingRows = $true; autoFilter = $true; autoWidth = $true
            orientation = 'Landscape'; paperSize = 'A4'; headerColorHex = '#2F5CFF'; columns = @()
        },
        @{
            name = '订单明细'; title = '订单明细'
            showTitle = $true; showSubTitle = $true
            subTitleTemplate = '导出时间：{date}'
            footers = @('共 {meta.cnt} 条')
            metaSql = 'SELECT COUNT(*) AS cnt FROM sales_orders'
            sql = 'SELECT order_no, region, amount FROM sales_orders WHERE order_date >= @StartDate ORDER BY amount DESC'
            freezeHeader = $true; alternatingRows = $true; autoFilter = $true; autoWidth = $true
            orientation = 'Landscape'; paperSize = 'A4'; headerColorHex = '#2F5CFF'; columns = @()
        }
    )
} | ConvertTo-Json -Depth 8

$body = @{
    id = 5; code = $d.code; name = $d.name; dataSourceId = 7
    sqlContent = $d.sqlContent; description = $d.description; category = $d.category
    outputType = $d.outputType; sheetConfigs = $cfg; parameters = $params
} | ConvertTo-Json -Depth 10
$bytes = [Text.Encoding]::UTF8.GetBytes($body)
try {
    $save = Invoke-RestMethod -Uri "$base/api/templates" -Method Post -Headers $h -ContentType 'application/json; charset=utf-8' -Body $bytes -TimeoutSec 60
}
catch {
    $sr = New-Object IO.StreamReader($_.Exception.Response.GetResponseStream())
    Write-Host "保存失败: $($sr.ReadToEnd())"
    exit 1
}
Write-Host "保存: success=$($save.success) $($save.message)"

$execParams = @{}
foreach ($p in $d.parameters) {
    $n = $p.paramName.TrimStart('@')
    $execParams[$n] = $p.defaultValue
}
if ($execParams.ContainsKey('StartDate')) { $execParams['StartDate'] = '2026-07-01' }
if ($execParams.ContainsKey('EndDate')) { $execParams['EndDate'] = '2026-12-31' }

$eb = @{ templateId = 5; parameters = $execParams; outputFormat = 'Excel' } | ConvertTo-Json -Depth 5
$r = Invoke-RestMethod -Uri "$base/api/reports/execute" -Method Post -Headers $h -ContentType 'application/json; charset=utf-8' -Body ([Text.Encoding]::UTF8.GetBytes($eb)) -TimeoutSec 120
Write-Host "执行: success=$($r.success) $($r.message) url=$($r.data.downloadUrl)"
if (-not $r.success) { exit 1 }

$tmp = Join-Path $env:TEMP 'export-check'
if (Test-Path $tmp) { Remove-Item $tmp -Recurse -Force }
New-Item -ItemType Directory -Path $tmp | Out-Null
$zip = Join-Path $tmp 'out.zip'
Invoke-WebRequest -Uri "$base$($r.data.downloadUrl)" -OutFile $zip -UseBasicParsing
Expand-Archive -Path $zip -DestinationPath (Join-Path $tmp 'x') -Force

$wb = Get-Content (Join-Path $tmp 'x/xl/workbook.xml') -Raw -Encoding UTF8
Write-Host "Sheet 名: $(([regex]::Matches($wb, '<sheet name="([^"]+)"') | ForEach-Object { $_.Groups[1].Value }) -join ' | ')"

$ssPath = Join-Path $tmp 'x/xl/sharedStrings.xml'
if (Test-Path $ssPath) {
    $ss = Get-Content $ssPath -Raw -Encoding UTF8
    $vals = [regex]::Matches($ss, '<t[^>]*>([^<]*)</t>') | ForEach-Object { $_.Groups[1].Value }
    Write-Host "前 30 个字符串:"
    $vals | Select-Object -First 30 | ForEach-Object { "  $_" }
    Write-Host "包含中文列头『销售区域』: $($vals -contains '销售区域')"
    Write-Host "包含标题『区域销售汇总表』: $($vals -contains '区域销售汇总表')"
}
