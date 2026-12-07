import axios, { type AxiosInstance, type AxiosRequestConfig } from 'axios'

export interface ApiResponse<T = any> {
  success: boolean
  data: T
  message?: string
  errorCode?: string
  totalCount: number
}

export interface PagedResponse<T> {
  items: T[]
  total: number
  pageIndex: number
  pageSize: number
  pageCount: number
}

const http: AxiosInstance = axios.create({
  baseURL: '/api',
  timeout: 120000
})

http.interceptors.request.use((config) => {
  const token = localStorage.getItem('dr_token')
  if (token) {
    config.headers = config.headers ?? {}
    config.headers.Authorization = `Bearer ${token}`
  }
  // 平台超管切换租户后，携带 X-Tenant-Id，后端据此构造租户上下文
  const tenantId = localStorage.getItem('dr_tenant_id')
  if (tenantId) {
    config.headers = config.headers ?? {}
    config.headers['X-Tenant-Id'] = tenantId
  }
  return config
})

http.interceptors.response.use(
  (resp) => resp,
  (error) => {
    const status = error.response?.status
    if (status === 401) {
      localStorage.removeItem('dr_token')
      localStorage.removeItem('dr_user')
      if (location.hash !== '#/login') location.hash = '#/login'
    }
    const body = error.response?.data
    const msg = body?.message || error.message || '请求失败'
    return Promise.reject(new Error(msg))
  }
)

async function unwrap<T>(p: Promise<{ data: ApiResponse<T> }>): Promise<T> {
  const { data: body } = await p
  if (!body.success) throw new Error(body.message || '操作失败')
  return body.data
}

export const api = {
  get: <T = any>(url: string, params?: any, config?: AxiosRequestConfig) =>
    unwrap<T>(http.get(url, { params, ...config })),
  post: <T = any>(url: string, body?: any, config?: AxiosRequestConfig) =>
    unwrap<T>(http.post(url, body, config)),
  put: <T = any>(url: string, body?: any) => unwrap<T>(http.put(url, body)),
  del: <T = any>(url: string) => unwrap<T>(http.delete(url))
}

// ---------------- 类型 ----------------

export interface LoginResult {
  token: string
  expiresAt: string
  user: {
    id: number
    username: string
    email: string
    displayName?: string
    role: number
    tenantId?: number
    tenantCode?: string
    tenantName?: string
  }
}

export interface DataSourceItem {
  id: number
  name: string
  dbType: number
  description?: string
  isActive: boolean
  metadataCount: number
  createdAt: string
}

export interface MetadataColumn {
  name: string
  dataType?: string
  isNullable: boolean
  isPrimaryKey: boolean
  comment?: string
}

export interface MetadataTable {
  name: string
  schema?: string
  columns: MetadataColumn[]
}

export interface MetadataTree {
  dataSourceId: number
  tables: MetadataTable[]
  views: string[]
  /** 视图及其字段（SQL 编辑器补全用） */
  viewTables?: MetadataTable[]
  functions: string[]
  procedures: string[]
  tableCount: number
  viewCount: number
  functionCount: number
  procedureCount: number
  columnCount: number
}

export interface TemplateItem {
  id: number
  code: string
  name: string
  dataSourceId: number
  dataSourceName: string
  category?: string
  outputType: number
  parameterCount: number
  isAiGenerated: boolean
  isActive: boolean
  updatedAt: string
  isPublic?: boolean
  cacheSeconds?: number
}

export interface ParameterDetail {
  id: number
  paramName: string
  paramType: number
  defaultValue?: string
  isRequired: boolean
  sourceType: number
  fixedValue?: string
  description?: string
  displayName?: string
  controlType?: string
  optionsJson?: string
  optionsSql?: string
}

export interface TemplateDetail {
  id: number
  code: string
  name: string
  dataSourceId: number
  dataSourceName: string
  sqlContent: string
  description?: string
  category?: string
  outputType: number
  sheetConfigs?: string
  parameters: ParameterDetail[]
  createdAt: string
  updatedAt: string
  chartConfig?: string
  timeoutSeconds?: number
  maxRows?: number
  cacheSeconds?: number
  pagingMode?: string
  isPublic?: boolean
}

export interface ReportResult {
  templateId?: number
  templateCode: string
  templateName: string
  executionTimeMs: number
  columns: string[]
  rows: Record<string, any>[]
  totalCount: number
  paginated: boolean
  pageCount?: number
  downloadUrl?: string
  cacheHit?: boolean
  truncated?: boolean
  chartConfig?: string
}

export interface ParameterOption {
  label: string
  value: string
}

export interface AiProviderItem {
  id: number
  name: string
  providerType: number
  endpointUrl?: string
  modelName: string
  maxTokens: number
  temperature: number
  isDefault: boolean
  isActive: boolean
  hasApiKey: boolean
  updatedAt: string
}

export interface McpServerItem {
  id: number
  name: string
  transport: string
  endpointUrl?: string
  hasAuth: boolean
  isActive: boolean
  description?: string
  updatedAt: string
}

export interface ExecutionLogItem {
  id: number
  tenantId: number
  tenantName?: string
  templateId: number
  templateName?: string
  templateCode?: string
  executedByName?: string
  rowCount?: number
  executionTimeMs?: number
  outputFormat: string
  status: string
  errorMessage?: string
  executedAt: string
}

export const DB_TYPES = [
  { label: 'PostgreSQL', value: 0 },
  { label: 'MySQL', value: 1 },
  { label: 'SQL Server', value: 2 },
  { label: 'Oracle', value: 3 },
  { label: 'SQLite', value: 4 },
  { label: '达梦 DM', value: 5 },
  { label: '人大金仓 Kingbase', value: 6 }
]

export const AI_PROVIDER_TYPES = [
  { label: 'OpenAI', value: 0 },
  { label: 'DeepSeek', value: 1 },
  { label: 'Ollama', value: 2 },
  { label: '自定义（OpenAI 兼容）', value: 3 }
]

export const ROLE_NAMES: Record<number, string> = {
  0: '超级管理员',
  1: '租户管理员',
  2: '普通用户',
  3: '只读用户'
}

export const PARAM_TYPES = [
  { label: '字符串', value: 0 },
  { label: '整数', value: 1 },
  { label: '长整数', value: 2 },
  { label: '小数', value: 3 },
  { label: '日期时间', value: 4 },
  { label: '仅日期', value: 5 },
  { label: '布尔', value: 6 },
  { label: 'GUID', value: 7 }
]

export const PARAM_SOURCES = [
  { label: '外部传入', value: 0 },
  { label: '固定值', value: 1 },
  { label: '系统上下文', value: 2 }
]
