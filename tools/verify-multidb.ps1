﻿﻿﻿﻿﻿﻿﻿# ==============================================
# 多数据库端到端验证：MySQL / SQL Server / Oracle / SQLite
# 前置：API 运行在 http://localhost:5000，各数据库演示数据已导入
# 用法：powershell -ExecutionPolicy Bypass -File tools/verify-multidb.ps1
# ==============================================
param(
    [string]$Base = "http://localhost:5000",
    [string]$Email = "tenantadmin@system.local",
    [string]$Password = "admin123",
    [string]$SqliteFile = "C:\Users\Lenovo\Desktop\report\data\demo_sqlite.db",
    [string]$Types = 'MySQL,SqlServer,Oracle,SQLite'
)

$ErrorActionPreference = 'Stop'
$script:Pass = 0
$script:Fail = 0
$script:Results = @()

function Step($name, $sb) {
    try {
        $r = & $sb
        Write-Host "  [PASS] $name" -ForegroundColor Green
        $script:Pass++
        return $r
    }
    catch {
        Write-Host "  [FAIL] $name -> $($_.Exception.Message)" -ForegroundColor Red
        $script:Fail++
        return $null
    }
}

function Invoke-Api($method, $path, $body, $token) {
    $uri = "$Base$path"
    $headers = @{}
    if ($token) { $headers.Authorization = "Bearer $token" }
    if ($null -eq $body) {
        return Invoke-RestMethod -Uri $uri -Method $method -Headers $headers -TimeoutSec 180
    }
    $json = $body | ConvertTo-Json -Depth 10 -Compress
    $bytes = [System.Text.Encoding]::UTF8.GetBytes($json)
    return Invoke-RestMethod -Uri $uri -Method $method -Headers $headers `
        -ContentType 'application/json; charset=utf-8' -Body $bytes -TimeoutSec 180
}

Write-Host "=== 登录 $Email ===" -ForegroundColor Cyan
$login = Invoke-Api 'Post' '/api/auth/login' @{ email = $Email; password = $Password } $null
if (-not $login.success) { throw "登录失败: $($login.message)" }
$token = $login.data.token
Write-Host "  租户: $($login.data.user.tenantName)" -ForegroundColor DarkGray

$sql = @'
SELECT region, COUNT(*) AS order_count, SUM(amount) AS total_amount
FROM sales_orders
WHERE order_date >= @StartDate
GROUP BY region
ORDER BY total_amount DESC
'@

$cases = @(
    @{ Key = 'MySQL'; DbType = 1; Name = 'MySQL 演示库'; Code = 'MYSQL_SALES'; Title = 'MySQL 区域销售汇总'
       Conn = 'Server=localhost;Port=3306;Database=sample_business;Uid=report;Pwd=report123;' },
    @{ Key = 'SqlServer'; DbType = 2; Name = 'SQL Server 演示库'; Code = 'MSSQL_SALES'; Title = 'SQL Server 区域销售汇总'
       Conn = 'Server=localhost,1433;Database=sample_business;User Id=sa;Password=Report123!Strong;TrustServerCertificate=True;' },
    @{ Key = 'Oracle'; DbType = 3; Name = 'Oracle 演示库'; Code = 'ORACLE_SALES'; Title = 'Oracle 区域销售汇总'
       Conn = 'Data Source=localhost:1521/FREEPDB1;User Id=report;Password=report123;' },
    @{ Key = 'SQLite'; DbType = 4; Name = 'SQLite 演示库'; Code = 'SQLITE_SALES'; Title = 'SQLite 区域销售汇总'
       Conn = "Data Source=$SqliteFile" }
)

$typeList = $Types -split ',' | ForEach-Object { $_.Trim() }
foreach ($case in ($cases | Where-Object { $typeList -contains $_.Key })) {
    Write-Host "`n=== $($case.Key) ===" -ForegroundColor Cyan

    # 1) 数据源（存在则复用）
    $dsId = 0
    Step "创建/复用数据源 $($case.Name)" {
        $all = Invoke-Api 'Get' '/api/datasources/all' $null $token
        $found = $all.data.items | Where-Object { $_.name -eq $case.Name } | Select-Object -First 1
        if ($found) { $script:dsId = $found.id; return }
        $r = Invoke-Api 'Post' '/api/datasources' @{
            name = $case.Name; dbType = $case.DbType
            connectionString = $case.Conn; description = "多库验证 · $($case.Key)"
        } $token
        if (-not $r.success) { throw $r.message }
        $script:dsId = $r.data.id
    } | Out-Null
    if ($dsId -eq 0) { continue }

    # 2) 测试连接
    Step "测试连接" {
        $r = Invoke-Api 'Post' '/api/datasources/test-connection' @{
            dbType = $case.DbType; connectionString = $case.Conn
        } $token
        if (-not $r.data.success) { throw $r.data.errorMessage }
        Write-Host "    版本: $($r.data.serverVersion)" -ForegroundColor DarkGray
    } | Out-Null

    # 3) 刷新元数据
    Step "刷新元数据" {
        $r = Invoke-Api 'Post' "/api/datasources/$dsId/refresh-metadata" $null $token
        if (-not $r.success) { throw $r.message }
        Write-Host "    表=$($r.data.tableCount) 视图=$($r.data.viewCount) 字段=$($r.data.columnCount)" -ForegroundColor DarkGray
        if ($r.data.tableCount -lt 1) { throw "未读取到任何表" }
    } | Out-Null

    # 4) 元数据树
    Step "元数据树" {
        $r = Invoke-Api 'Get' "/api/datasources/$dsId/metadata" $null $token
        if (-not $r.success) { throw $r.message }
        $t = $r.data.tables | Where-Object { $_.name -eq 'sales_orders' } | Select-Object -First 1
        if (-not $t) { throw "元数据树缺少 sales_orders" }
        Write-Host "    sales_orders 字段数: $($t.columns.Count)" -ForegroundColor DarkGray
    } | Out-Null

    # 5) 模板（存在则复用）
    $tplId = 0
    Step "创建/复用模板 $($case.Code)" {
        $list = Invoke-Api 'Get' '/api/templates?pageIndex=1&pageSize=200' $null $token
        $found = $list.data.items | Where-Object { $_.code -eq $case.Code } | Select-Object -First 1
        # 已存在则用同一份 SQL/参数覆盖，避免手工改过模板后与脚本预期不一致
        $r = Invoke-Api 'Post' '/api/templates' @{
            id = $(if ($found) { $found.id } else { $null })
            code = $case.Code; name = $case.Title
            dataSourceId = $dsId; sqlContent = $sql
            description = "多库验证模板（$($case.Key)）"; category = '多库验证'
            parameters = @(@{
                paramName = 'StartDate'; paramType = 5; sourceType = 0
                defaultValue = '2026-07-01'; isRequired = $true; description = '统计起始日期'
            })
        } $token
        if (-not $r.success) { throw $r.message }
        $script:tplId = $r.data.id
    } | Out-Null
    if ($tplId -eq 0) { continue }

    # 6) 执行报表
    Step "执行报表（JSON）" {
        $r = Invoke-Api 'Post' '/api/reports/execute' @{
            templateId = $tplId; parameters = @{ StartDate = '2026-07-01' }; outputFormat = 'Json'
        } $token
        if (-not $r.success) { throw $r.message }
        Write-Host "    返回 $($r.data.rows.Count) 行，耗时 $($r.data.executionTimeMs)ms" -ForegroundColor DarkGray
        if ($r.data.rows.Count -lt 1) { throw "没有返回数据" }
    } | Out-Null

    # 7) 导出 Excel 并下载
    Step "导出并下载 Excel" {
        $r = Invoke-Api 'Post' '/api/reports/execute' @{
            templateId = $tplId; parameters = @{ StartDate = '2026-07-01' }; outputFormat = 'Excel'
        } $token
        if (-not $r.success) { throw $r.message }
        $url = $r.data.downloadUrl
        if (-not $url) { throw "未返回下载地址" }
        $f = Invoke-WebRequest -Uri "$Base$url" -UseBasicParsing -TimeoutSec 60
        Write-Host "    $url ($($f.RawContentLength) 字节)" -ForegroundColor DarkGray
        if ($f.RawContentLength -lt 1000) { throw "导出文件异常" }
    } | Out-Null

    $script:Results += [pscustomobject]@{ 数据库 = $case.Key; 数据源ID = $dsId; 模板ID = $tplId }
}

Write-Host "`n=============================================" -ForegroundColor Cyan
$script:Results | Format-Table -AutoSize
Write-Host " 通过: $script:Pass   失败: $script:Fail" -ForegroundColor $(if ($script:Fail -gt 0) { 'Red' } else { 'Green' })
if ($script:Fail -gt 0) { exit 1 }
