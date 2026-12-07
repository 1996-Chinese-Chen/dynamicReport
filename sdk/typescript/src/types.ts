export interface OpenParameter {
  name: string
  type: string
  required: boolean
  defaultValue?: string | null
  description?: string | null
}

export interface OpenTemplate {
  id: number
  code: string
  name: string
  category?: string | null
  description?: string | null
  outputType: string
  parameters: OpenParameter[]
}

export type ReportParameters = Record<string, unknown>

export interface ReportData {
  templateCode: string
  templateName: string
  executionTimeMs: number
  columns: string[]
  rows: Record<string, unknown>[]
  totalCount: number
  paginated: boolean
  pageCount?: number | null
  downloadUrl?: string | null
}

export interface SignedFile {
  fileName: string
  url: string
  expiresAt: string
}

export type RunFormat = 'xlsx' | 'csv'

export interface ApiResponse<T> {
  success: boolean
  data?: T
  message?: string | null
  errorCode?: string | null
}
