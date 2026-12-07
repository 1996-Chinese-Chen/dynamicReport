import type {
  ApiResponse, OpenTemplate, ReportData, ReportParameters, RunFormat, SignedFile
} from './types.js'

export interface DynamicReportClientOptions {
  /** 服务地址，例如 http://localhost:5000 */
  baseUrl: string
  /** 在「API 密钥」页面生成，仅显示一次 */
  apiKey: string
  /** 可注入自定义 fetch（Node 18+ 自带全局 fetch） */
  fetch?: typeof fetch
}

export class DynamicReportError extends Error {
  readonly errorCode?: string
  readonly status?: number

  constructor(message: string, errorCode?: string, status?: number) {
    super(message)
    this.name = 'DynamicReportError'
    this.errorCode = errorCode
    this.status = status
  }
}

/**
 * 动态报表 SDK 客户端。
 *
 * const client = new DynamicReportClient({ baseUrl: 'http://localhost:5000', apiKey: 'dr_xxx' })
 * const templates = await client.getTemplates()
 * const url = await client.runToUrl(15, { startDate: '2026-01-01' })
 */
export class DynamicReportClient {
  private readonly baseUrl: string
  private readonly apiKey: string
  private readonly fetchFn: typeof fetch

  constructor(options: DynamicReportClientOptions) {
    if (!options.baseUrl) throw new Error('baseUrl 不能为空')
    if (!options.apiKey) throw new Error('apiKey 不能为空')
    this.baseUrl = options.baseUrl.replace(/\/+$/, '')
    this.apiKey = options.apiKey
    this.fetchFn = options.fetch ?? fetch
  }

  /** 获取当前密钥可调用的模板及参数定义 */
  getTemplates(): Promise<OpenTemplate[]> {
    return this.request<OpenTemplate[]>('GET', '/api/open/templates')
  }

  /** 预览报表数据（默认最多 50 行，上限 500） */
  preview(templateId: number, parameters?: ReportParameters, maxRows = 50): Promise<ReportData> {
    return this.request<ReportData>('POST', `/api/open/reports/${templateId}/preview`, {
      parameters, maxRows
    })
  }

  /** 生成报表并直接返回 JSON 数据（可分页） */
  runJson(
    templateId: number, parameters?: ReportParameters, pageSize = 0, pageIndex = 1
  ): Promise<ReportData> {
    return this.request<ReportData>('POST', `/api/open/reports/${templateId}/run`, {
      parameters, format: 'json', pageSize, pageIndex
    })
  }

  /** 生成 Excel/CSV 并返回短期有效的下载链接（预签名，无需再带密钥） */
  runToUrl(
    templateId: number, parameters?: ReportParameters, format: RunFormat = 'xlsx'
  ): Promise<SignedFile> {
    return this.request<SignedFile>('POST', `/api/open/reports/${templateId}/run`, {
      parameters, format, delivery: 'url'
    })
  }

  /** 生成 Excel/CSV 并直接返回文件（浏览器端可直接触发下载） */
  async runToFile(
    templateId: number, parameters?: ReportParameters, format: RunFormat = 'xlsx'
  ): Promise<{ blob: Blob; fileName: string }> {
    const response = await this.fetchFn(`${this.baseUrl}/api/open/reports/${templateId}/run`, {
      method: 'POST',
      headers: this.headers(true),
      body: JSON.stringify({ parameters, format, delivery: 'file' })
    })

    if (!response.ok) {
      const message = await this.errorMessage(response)
      throw new DynamicReportError(message, undefined, response.status)
    }

    const disposition = response.headers.get('content-disposition') ?? ''
    const star = /filename\*=UTF-8''([^;]+)/i.exec(disposition)
    const plain = /filename="?([^";]+)"?/i.exec(disposition)
    const fileName = decodeURIComponent(star?.[1] ?? plain?.[1] ?? `report.${format}`)
    return { blob: await response.blob(), fileName }
  }

  /** 下载签名 URL 对应的文件 */
  async download(url: string): Promise<Blob> {
    const response = await this.fetchFn(url)
    if (!response.ok) throw new DynamicReportError(`下载失败：HTTP ${response.status}`, undefined, response.status)
    return response.blob()
  }

  private headers(json = false): Record<string, string> {
    return {
      'X-Api-Key': this.apiKey,
      ...(json ? { 'Content-Type': 'application/json' } : {})
    }
  }

  private async request<T>(method: 'GET' | 'POST', path: string, body?: unknown): Promise<T> {
    const response = await this.fetchFn(`${this.baseUrl}${path}`, {
      method,
      headers: this.headers(body !== undefined),
      body: body === undefined ? undefined : JSON.stringify(body)
    })

    const text = await response.text()
    let wrapper: ApiResponse<T> | null = null
    try { wrapper = JSON.parse(text) as ApiResponse<T> } catch { /* 忽略非 JSON */ }

    if (!response.ok || !wrapper?.success) {
      throw new DynamicReportError(
        wrapper?.message ?? `请求失败：HTTP ${response.status}`,
        wrapper?.errorCode ?? undefined,
        response.status
      )
    }
    return wrapper.data as T
  }

  private async errorMessage(response: Response): Promise<string> {
    try {
      const text = await response.text()
      const wrapper = JSON.parse(text) as ApiResponse<unknown>
      return wrapper.message ?? `请求失败：HTTP ${response.status}`
    } catch {
      return `请求失败：HTTP ${response.status}`
    }
  }
}
