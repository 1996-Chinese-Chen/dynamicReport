﻿﻿﻿﻿﻿﻿﻿$ErrorActionPreference = 'Stop'
$base = "http://localhost:5000"
$script:pass = 0
$script:fail = 0

function Step($name, $fn) {
    try {
        $r = & $fn
        Write-Host "  [PASS] $name" -ForegroundColor Green
        $script:pass++
        return $r
    }
    catch {
        Write-Host "  [FAIL] $name -> $($_.Exception.Message)" -ForegroundColor Red
        $script:fail++
        return $null
    }
}

function Post($url, $body, $token) {
    $h = @{ 'Content-Type' = 'application/json; charset=utf-8' }
    if ($token) { $h['Authorization'] = "Bearer $token" }
    # PowerShell 5 直接用字符串 body 时中文会变成 ??，必须显式按 UTF-8 字节提交
    $json = $body | ConvertTo-Json -Depth 8 -Compress
    $bytes = [System.Text.Encoding]::UTF8.GetBytes($json)
    Invoke-RestMethod -Uri "$base$url" -Method Post -Headers $h -Body $bytes
}

function Get2($url, $token) {
    $h = @{}
    if ($token) { $h['Authorization'] = "Bearer $token" }
    Invoke-RestMethod -Uri "$base$url" -Method Get -Headers $h
}

Write-Host "`n=== 1. 健康检查 ===" -ForegroundColor Cyan
Step "GET /health" { $h = Get2 "/health"; if ($h.status -ne "Healthy") { throw "unhealthy" }; $h } | Out-Null

Write-Host "`n=== 2. 超级管理员登录 ===" -ForegroundColor Cyan
$sa = Step "POST /api/auth/login (admin@system.local)" {
    $r = Post "/api/auth/login" @{ email = "admin@system.local"; password = "admin123" }
    if (-not $r.success) { throw "登录失败: $($r.message)" }
    $r.data
}
$saToken = $sa.token

Write-Host "`n=== 3. 创建租户 DEMO ===" -ForegroundColor Cyan
$tenantEmail = "demo_admin@demo.local"
$tenantPwd = "demo123456"
$tenant = Step "POST /api/tenants" {
    $r = Post "/api/tenants" @{
        code = "DEMO"; name = "演示租户"; description = "端到端验证租户"
        adminEmail = $tenantEmail; adminPassword = $tenantPwd
        maxUsers = 50; maxDatasources = 10
    } $saToken
    if (-not $r.success) {
        if ($r.errorCode -in @('FORBIDDEN', 'DUPLICATE')) { return @{ skipped = $true } }
        throw "创建失败: $($r.message)"
    }
    $r.data
}
if ($tenant.skipped) { Write-Host "  (租户已存在，跳过创建)" -ForegroundColor Yellow }

Write-Host "`n=== 4. 租户管理员登录 ===" -ForegroundColor Cyan
$ta = Step "POST /api/auth/login ($tenantEmail)" {
    $r = Post "/api/auth/login" @{ email = $tenantEmail; password = $tenantPwd }
    if (-not $r.success) { throw "登录失败: $($r.message)" }
    $r.data
}
$taToken = $ta.token
Write-Host "  租户ID=$($ta.user.tenantId) 角色=$($ta.user.role) 名称=$($ta.user.tenantName)" -ForegroundColor DarkGray

Write-Host "`n=== 5. 创建数据源（指向 demo_business） ===" -ForegroundColor Cyan
$dsConn = "Host=localhost;Port=5432;Database=demo_business;Username=report;Password=report123"
$ds = Step "POST /api/datasources" {
    $list = Get2 "/api/datasources?pageIndex=1&pageSize=50" $taToken
    $exist = $list.data.items | Where-Object { $_.name -eq '演示销售库' } | Select-Object -First 1
    if ($exist) { return @{ id = $exist.id; name = $exist.name; reused = $true } }
    $r = Post "/api/datasources" @{ name = "演示销售库"; dbType = 0; connectionString = $dsConn; description = "演示业务库" } $taToken
    if (-not $r.success) { throw "创建失败: $($r.message)" }
    $r.data
}
$dsId = $ds.id
Write-Host "  数据源ID=$dsId" -ForegroundColor DarkGray

Write-Host "`n=== 6. 测试连接 ===" -ForegroundColor Cyan
Step "POST /api/datasources/test-connection" {
    $r = Post "/api/datasources/test-connection" @{ dbType = 0; connectionString = $dsConn } $taToken
    if (-not $r.data.success) { throw "连接失败: $($r.data.errorMessage)" }
    Write-Host "  PostgreSQL 版本: $($r.data.serverVersion)" -ForegroundColor DarkGray
    $r.data
} | Out-Null

Write-Host "`n=== 7. 刷新元数据 ===" -ForegroundColor Cyan
$meta = Step "POST /api/datasources/$dsId/refresh-metadata" {
    $r = Post "/api/datasources/$dsId/refresh-metadata" @{} $taToken
    if (-not $r.success) { throw "刷新失败: $($r.message)" }
    Write-Host "  表=$($r.data.tableCount) 视图=$($r.data.viewCount) 函数=$($r.data.functionCount) 字段=$($r.data.columnCount)" -ForegroundColor DarkGray
    $r.data
}

Write-Host "`n=== 8. 查询元数据树 ===" -ForegroundColor Cyan
Step "GET /api/datasources/$dsId/metadata" {
    $r = Get2 "/api/datasources/$dsId/metadata" $taToken
    if (-not $r.success) { throw $r.message }
    $t = $r.data.tables | Where-Object { $_.name -eq 'sales_orders' }
    if (-not $t) { throw "未找到 sales_orders 表" }
    Write-Host "  sales_orders 字段数: $($t.columns.Count)" -ForegroundColor DarkGray
    $r.data
} | Out-Null

Write-Host "`n=== 9. 创建报表模板 ===" -ForegroundColor Cyan
$tplSql = @"
SELECT
    region AS "区域",
    COUNT(*) AS "订单数",
    SUM(quantity) AS "销售件数",
    ROUND(SUM(amount), 2) AS "销售金额"
FROM sales_orders
WHERE order_date >= @StartDate
GROUP BY region
ORDER BY SUM(amount) DESC
"@
$tpl = Step "POST /api/templates" {
    $list = Get2 "/api/templates?pageIndex=1&pageSize=50" $taToken
    $exist = $list.data.items | Where-Object { $_.code -eq 'SALES_BY_REGION' } | Select-Object -First 1
    if ($exist) { return @{ id = $exist.id; code = $exist.code; reused = $true } }
    $r = Post "/api/templates" @{
        code = "SALES_BY_REGION"; name = "区域销售汇总"
        dataSourceId = $dsId; sqlContent = $tplSql
        description = "按区域统计销售额"; category = "销售分析"
        outputType = 0
    } $taToken
    if (-not $r.success) { throw "创建失败: $($r.message)" }
    $r.data
}
$tplId = $tpl.id
Write-Host "  模板ID=$tplId" -ForegroundColor DarkGray

Write-Host "`n=== 10. 模板详情（参数自动提取） ===" -ForegroundColor Cyan
Step "GET /api/templates/$tplId" {
    $r = Get2 "/api/templates/$tplId" $taToken
    if (-not $r.success) { throw $r.message }
    Write-Host "  自动识别参数: $(($r.data.parameters | ForEach-Object { $_.paramName }) -join ', ')" -ForegroundColor DarkGray
    $r.data
} | Out-Null

Write-Host "`n=== 11. SQL 预览 ===" -ForegroundColor Cyan
Step "POST /api/templates/preview-sql" {
    $r = Post "/api/templates/preview-sql" @{
        dataSourceId = $dsId
        sql = "SELECT * FROM sales_orders WHERE region = @Region LIMIT 5"
        parameters = @{ "@Region" = "华东" }
        maxRows = 5
    } $taToken
    if (-not $r.success) { throw $r.message }
    Write-Host "  返回 $($r.data.rows.Count) 行，耗时 $($r.data.executionTimeMs)ms" -ForegroundColor DarkGray
    $r.data
} | Out-Null

Write-Host "`n=== 12. 执行报表（JSON） ===" -ForegroundColor Cyan
$run = Step "POST /api/reports/execute" {
    $r = Post "/api/reports/execute" @{
        templateId = $tplId
        parameters = @{ "@StartDate" = "2026-01-01" }
        outputFormat = "Json"
    } $taToken
    if (-not $r.success) { throw $r.message }
    Write-Host "  返回 $($r.data.rows.Count) 行，总记录 $($r.data.totalCount)，耗时 $($r.data.executionTimeMs)ms" -ForegroundColor DarkGray
    $r.data.rows | Select-Object -First 3 | ForEach-Object { Write-Host "    $($_ | ConvertTo-Json -Compress)" -ForegroundColor DarkGray }
    $r.data
}

Write-Host "`n=== 13. 导出 Excel ===" -ForegroundColor Cyan
$export = Step "POST /api/reports/execute (Excel)" {
    $r = Post "/api/reports/execute" @{
        templateId = $tplId
        parameters = @{ "@StartDate" = "2026-01-01" }
        outputFormat = "Excel"
    } $taToken
    if (-not $r.success) { throw $r.message }
    if (-not $r.data.downloadUrl) { throw "未返回 downloadUrl" }
    Write-Host "  下载地址: $($r.data.downloadUrl)" -ForegroundColor DarkGray
    $r.data
}
if ($export -and $export.downloadUrl) {
    Step "GET $($export.downloadUrl)（文件可下载）" {
        $resp = Invoke-WebRequest -Uri "$base$($export.downloadUrl)" -UseBasicParsing
        if ($resp.StatusCode -ne 200) { throw "HTTP $($resp.StatusCode)" }
        $size = $resp.RawContentLength
        Write-Host "  文件大小: $size 字节" -ForegroundColor DarkGray
        if ($size -lt 2000) { throw "文件大小异常" }
        $size
    } | Out-Null
    $localFile = Join-Path (Get-Location) ($export.downloadUrl.TrimStart('/').Replace('/', '\'))
    if (Test-Path $localFile) {
        Write-Host "  本地已生成: $localFile" -ForegroundColor DarkGray
    }
}

Write-Host "`n=== 14. 导出 CSV ===" -ForegroundColor Cyan
Step "POST /api/reports/execute (Csv)" {
    $r = Post "/api/reports/execute" @{
        templateId = $tplId
        parameters = @{ "@StartDate" = "2026-01-01" }
        outputFormat = "Csv"
    } $taToken
    if (-not $r.success) { throw $r.message }
    Write-Host "  CSV: $($r.data.downloadUrl)" -ForegroundColor DarkGray
    $r.data
} | Out-Null

Write-Host "`n=== 15. 执行日志 ===" -ForegroundColor Cyan
Step "GET /api/logs/executions" {
    $r = Get2 "/api/logs/executions?pageIndex=1&pageSize=5" $taToken
    if (-not $r.success) { throw $r.message }
    Write-Host "  日志条数: $($r.data.totalCount)" -ForegroundColor DarkGray
    $r.data
} | Out-Null

Write-Host "`n=== 16. MCP Server（官方 SDK） ===" -ForegroundColor Cyan
Step "POST /mcp initialize" {
    $h = @{
        'Content-Type' = 'application/json'
        'Accept' = 'application/json, text/event-stream'
        'Authorization' = "Bearer $taToken"
    }
    $body = '{"jsonrpc":"2.0","id":1,"method":"initialize","params":{"protocolVersion":"2024-11-05","capabilities":{},"clientInfo":{"name":"verify","version":"1.0"}}}'
    $resp = Invoke-WebRequest -Uri "$base/mcp" -Method Post -Headers $h -Body $body -UseBasicParsing
    if ($resp.StatusCode -ne 200) { throw "HTTP $($resp.StatusCode)" }
    Write-Host "  initialize 返回 $($resp.Content.Length) 字节" -ForegroundColor DarkGray
    $resp.Content
} | Out-Null

Step "POST /mcp tools/list" {
    $h = @{
        'Content-Type' = 'application/json'
        'Accept' = 'application/json, text/event-stream'
        'Authorization' = "Bearer $taToken"
    }
    $body = '{"jsonrpc":"2.0","id":2,"method":"tools/list","params":{}}'
    $resp = Invoke-WebRequest -Uri "$base/mcp" -Method Post -Headers $h -Body $body -UseBasicParsing
    $c = $resp.Content
    if ($c -match 'list_datasources') {
        Write-Host "  已暴露工具包含 list_datasources" -ForegroundColor DarkGray
    }
    else {
        Write-Host "  响应片段: $($c.Substring(0, [Math]::Min(300, $c.Length)))" -ForegroundColor DarkGray
    }
    $resp.Content
} | Out-Null

Write-Host "`n=== 17. 外接 MCP 配置 CRUD ===" -ForegroundColor Cyan
Step "POST /api/mcp-servers" {
    $r = Post "/api/mcp-servers" @{
        name = "外部示例 MCP"; transport = "sse"
        endpointUrl = "https://example.com/sse"
        description = "用于验证外接 MCP 配置能力"
        isActive = $false
    } $taToken
    if (-not $r.success) { throw $r.message }
    $script:mcpId = $r.data
    Write-Host "  已创建 ID=$($r.data)" -ForegroundColor DarkGray
    $r.data
} | Out-Null
Step "GET /api/mcp-servers" {
    $r = Get2 "/api/mcp-servers" $taToken
    if (-not $r.success) { throw $r.message }
    Write-Host "  外接 MCP 数量: $($r.data.Count)" -ForegroundColor DarkGray
    $r.data
} | Out-Null
Step "DELETE /api/mcp-servers/$($script:mcpId)" {
    $h = @{ 'Authorization' = "Bearer $taToken" }
    $r = Invoke-RestMethod -Uri "$base/api/mcp-servers/$($script:mcpId)" -Method Delete -Headers $h
    if (-not $r.success) { throw $r.message }
    $r
} | Out-Null

Write-Host "`n=== 18. AI Provider 配置 CRUD ===" -ForegroundColor Cyan
Step "POST /api/ai/providers" {
    $r = Post "/api/ai/providers" @{
        name = "DeepSeek 官方"; providerType = 1
        endpointUrl = "https://api.deepseek.com/v1"
        apiKey = "sk-verify-placeholder"
        modelName = "deepseek-chat"
        maxTokens = 4096; temperature = 0.3
        isDefault = $true; isActive = $true
    } $taToken
    if (-not $r.success) { throw $r.message }
    $script:aiId = $r.data
    Write-Host "  已创建 AI Provider ID=$($r.data)" -ForegroundColor DarkGray
    $r.data
} | Out-Null
Step "GET /api/ai/providers（API Key 已掩码）" {
    $r = Get2 "/api/ai/providers" $taToken
    if (-not $r.success) { throw $r.message }
    $p = $r.data | Select-Object -First 1
    Write-Host "  名称=$($p.name) 模型=$($p.modelName) 有Key=$($p.hasApiKey) 默认=$($p.isDefault)" -ForegroundColor DarkGray
    $r.data
} | Out-Null
Step "DELETE /api/ai/providers/$($script:aiId)" {
    $h = @{ 'Authorization' = "Bearer $taToken" }
    $r = Invoke-RestMethod -Uri "$base/api/ai/providers/$($script:aiId)" -Method Delete -Headers $h
    if (-not $r.success) { throw $r.message }
    $r
} | Out-Null

Write-Host "`n=== 19. 用户与权限 ===" -ForegroundColor Cyan
Step "GET /api/users/me" {
    $r = Get2 "/api/users/me" $taToken
    if (-not $r.success) { throw $r.message }
    Write-Host "  $($r.data.username) / $($r.data.role)" -ForegroundColor DarkGray
    $r.data
} | Out-Null
Step "GET /api/users" {
    $r = Get2 "/api/users" $taToken
    if (-not $r.success) { throw $r.message }
    Write-Host "  用户数: $($r.data.Count)" -ForegroundColor DarkGray
    $r.data
} | Out-Null

Write-Host "`n=== 20. 校验器与错误处理 ===" -ForegroundColor Cyan
Step "非法登录应返回 400 校验错误" {
    try {
        $h = @{ 'Content-Type' = 'application/json' }
        Invoke-RestMethod -Uri "$base/api/auth/login" -Method Post -Headers $h -Body '{"email":"","password":""}' | Out-Null
        throw "应当失败但成功了"
    }
    catch {
        $resp = $_.Exception.Response
        if ($null -eq $resp) { throw "无响应对象" }
        $code = [int]$resp.StatusCode
        if ($code -ne 400) { throw "期望 400，实际 $code" }
        Write-Host "  正确返回 HTTP 400" -ForegroundColor DarkGray
        $code
    }
} | Out-Null

Step "越权访问其它租户模板应被拒" {
    $h = @{ 'Authorization' = "Bearer $taToken" }
    $r = Invoke-RestMethod -Uri "$base/api/templates/999999" -Method Get -Headers $h
    if ($r.success) { throw "不应成功" }
    Write-Host "  正确拒绝: $($r.errorCode)" -ForegroundColor DarkGray
    $r
} | Out-Null

Write-Host "`n=============================================" -ForegroundColor Cyan
Write-Host " 通过: $script:pass   失败: $script:fail" -ForegroundColor $(if ($script:fail -eq 0) { 'Green' } else { 'Red' })
Write-Host "=============================================`n" -ForegroundColor Cyan

if ($script:fail -gt 0) { exit 1 }
