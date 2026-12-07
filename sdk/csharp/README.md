# DynamicReport.Sdk（C#）

## 引用

把 `sdk/csharp` 目录加入你的解决方案，或直接引用 `DynamicReport.Sdk.csproj`：

```xml
<ProjectReference Include="..\sdk\csharp\DynamicReport.Sdk.csproj" />
```

目标框架 `net8.0`，无第三方依赖。

## 使用

```csharp
using DynamicReport.Sdk;

using var client = new DynamicReportClient(
    baseUrl: "http://localhost:5000",
    apiKey: "dr_xxx");   // 在「API 密钥」页面生成

// 1. 可调用的模板与参数
foreach (var t in await client.GetTemplatesAsync())
    Console.WriteLine($"{t.Id} {t.Name} {string.Join(',', t.Parameters.Select(p => p.Name))}");

// 2. 预览（最多 500 行）
var preview = await client.PreviewAsync(15, new { startDate = "2026-01-01" }, maxRows: 20);

// 3. 直接拿 JSON 数据（可分页）
var data = await client.RunJsonAsync(15, new { startDate = "2026-01-01" }, pageSize: 100, pageIndex: 1);

// 4. 生成 Excel 并拿到短期下载链接
var signed = await client.RunToUrlAsync(15, new { startDate = "2026-01-01" }, format: "xlsx");
var bytes = await client.DownloadAsync(signed.Url);
await File.WriteAllBytesAsync(signed.FileName, bytes);

// 5. 生成 Excel 直接返回文件内容
var (content, fileName) = await client.RunToFileAsync(15, new { startDate = "2026-01-01" });
await File.WriteAllBytesAsync(fileName, content);
```

## 异常

失败时抛 `DynamicReportException`：

- `StatusCode`：HTTP 状态码（401 密钥无效/禁用，403 无权限调用该模板，400 参数或 SQL 错误）；
- `ErrorCode`：如 `API_KEY_SCOPE_DENIED`、`TEMPLATE_NOT_FOUND`；
- `Message`：后端返回的中文错误信息。
