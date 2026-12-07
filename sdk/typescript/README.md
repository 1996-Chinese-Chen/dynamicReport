# dynamic-report-sdk（TypeScript / JavaScript）

支持浏览器与 Node 18+（自带 `fetch`）。

## 构建

```bash
cd sdk/typescript
npm install
npm run build      # 生成 dist/*.js 与 dist/*.d.ts
```

## 使用

```ts
import { DynamicReportClient } from 'dynamic-report-sdk'

const client = new DynamicReportClient({
  baseUrl: 'http://localhost:5000',
  apiKey: 'dr_xxx' // 在「API 密钥」页面生成
})

// 1. 模板与参数
const templates = await client.getTemplates()

// 2. 预览（最多 500 行）
const preview = await client.preview(15, { startDate: '2026-01-01' }, 20)

// 3. 直接拿 JSON 数据
const data = await client.runJson(15, { startDate: '2026-01-01' }, 100, 1)

// 4. 生成 Excel 并拿到下载链接
const signed = await client.runToUrl(15, { startDate: '2026-01-01' })
const blob = await client.download(signed.url)

// 5. 直接拿文件（浏览器可触发下载）
const { blob: file, fileName } = await client.runToFile(15, { startDate: '2026-01-01' })
const a = document.createElement('a')
a.href = URL.createObjectURL(file)
a.download = fileName
a.click()
```

Node 环境保存文件：

```ts
import { writeFile } from 'node:fs/promises'
const { blob, fileName } = await client.runToFile(15, { startDate: '2026-01-01' })
await writeFile(fileName, Buffer.from(await blob.arrayBuffer()))
```

## 异常

失败时抛 `DynamicReportError`，包含 `message`、`errorCode`、`status`：

```ts
try {
  await client.runJson(5, {})
} catch (e) {
  if (e instanceof DynamicReportError && e.status === 403) {
    console.log('该密钥无权调用此模板')
  }
}
```
