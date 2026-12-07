# 动态报表 SDK

第三方系统通过「API 密钥」调用本系统生成报表。密钥由租户自己创建，只能访问被勾选的报表模板。

## 1. 创建密钥

登录系统 → 左侧「API 密钥」→「生成密钥」：

- 填写名称；
- 勾选该密钥允许调用的报表模板（不勾选表示全部模板）；
- 可选过期时间；
- 保存后**完整密钥只显示一次**（形如 `dr_431491c90f629f1018ea8c4115d78dbd`），请立即保存。

## 2. 认证方式

所有开放接口都在请求头带密钥：

```
X-Api-Key: dr_xxx
```

也支持 `Authorization: ApiKey dr_xxx`。密钥无效、被禁用或已过期返回 `401`；调用未授权的模板返回 `403`（`API_KEY_SCOPE_DENIED`）。

## 3. 开放接口

| 方法 | 路径 | 说明 |
| --- | --- | --- |
| GET | `/api/open/templates` | 当前密钥可调用的模板及参数定义 |
| POST | `/api/open/reports/{templateId}/preview` | 预览数据，`{"parameters":{...},"maxRows":50}`，最多 500 行 |
| POST | `/api/open/reports/{templateId}/run` | 生成报表，见下 |
| GET | `/api/open/download?token=...` | 用签名 URL 下载文件（无需密钥，默认 30 分钟有效） |

`run` 的请求体：

```json
{
  "parameters": { "startDate": "2026-01-01", "endDate": "2026-12-31" },
  "format": "xlsx",          // json | xlsx | csv
  "delivery": "url",         // json 时忽略；file=直接返回文件流；url=返回签名下载链接
  "pageSize": 0,
  "pageIndex": 1
}
```

- `format=json`：返回 `{ success, data: { columns, rows, totalCount, ... } }`，支持 `pageSize/pageIndex` 分页。
- `format=xlsx|csv` + `delivery=file`：响应体直接是文件（`Content-Disposition: attachment`，文件名为报表名称）。
- `format=xlsx|csv` + `delivery=url`：返回 `{ fileName, url, expiresAt }`，`url` 为预签名链接，可直接给浏览器下载。

参数名使用模板里定义的名称，`@` 可带可不带（`startDate` 与 `@startDate` 等价）。

## 4. C# SDK

见 [csharp/README.md](csharp/README.md)。

```csharp
using DynamicReport.Sdk;

using var client = new DynamicReportClient("http://localhost:5000", "dr_xxx");
var templates = await client.GetTemplatesAsync();
var preview = await client.PreviewAsync(15, new { startDate = "2026-01-01" }, maxRows: 20);

var signed = await client.RunToUrlAsync(15, new { startDate = "2026-01-01" });
var bytes = await client.DownloadAsync(signed.Url);

var (content, fileName) = await client.RunToFileAsync(15, new { startDate = "2026-01-01" });
await File.WriteAllBytesAsync(fileName, content);
```

## 5. TypeScript / JavaScript SDK

见 [typescript/README.md](typescript/README.md)。

```ts
import { DynamicReportClient } from 'dynamic-report-sdk'

const client = new DynamicReportClient({ baseUrl: 'http://localhost:5000', apiKey: 'dr_xxx' })
const templates = await client.getTemplates()
const signed = await client.runToUrl(15, { startDate: '2026-01-01' })
const blob = await client.download(signed.url)
```

## 6. 安全建议

- 密钥只在服务端保存，不要写进前端页面或公开仓库；
- 按最小权限勾选模板；
- 为不同系统分别创建密钥，便于单独停用/删除；
- 下载链接默认 30 分钟过期，可通过配置 `ApiKey:DownloadUrlMinutes` 调整（1–1440）；
- 生产环境建议配置独立的 `ApiKey:DownloadSecret`（不配置时回退使用 JWT Secret）。
