<script setup lang="ts">
import { ref, computed, onMounted, onUnmounted, watch, h, nextTick } from 'vue'
import { useRoute, useRouter } from 'vue-router'
import {
  NButton, NIcon, NInput, NSelect, NTag, NTabs, NTabPane, NDataTable, NSwitch,
  NInputNumber, NModal, NForm, NFormItem, useMessage, NSpin, NEmpty, NTooltip,
  NCheckbox, NDivider, NAlert, NScrollbar, NColorPicker
} from 'naive-ui'
import type { DataTableColumns } from 'naive-ui'
import {
  ArrowBackOutline, SaveOutline, PlayCircleOutline, AddOutline, TrashOutline,
  SparklesOutline, RefreshOutline, DocumentTextOutline, LayersOutline, EyeOutline,
  ChevronDownOutline, ChevronForwardOutline, SettingsOutline, TimeOutline,
  GitBranchOutline
} from '@vicons/ionicons5'
import SqlEditor from '@/components/SqlEditor.vue'
import ReportChart, { type ChartConfig } from '@/components/ReportChart.vue'
import {
  api, DB_TYPES, PARAM_TYPES, PARAM_SOURCES,
  type TemplateDetail, type DataSourceItem, type PagedResponse,
  type MetadataTree, type ReportResult
} from '@/api'
import { useAuthStore } from '@/stores/auth'

const route = useRoute()
const router = useRouter()
const message = useMessage()
const auth = useAuthStore()

const isNew = computed(() => route.params.id === 'new')
const templateId = computed(() => (isNew.value ? 0 : Number(route.params.id)))

const loading = ref(false)
const saving = ref(false)
const savedId = ref(0)

const form = ref({
  code: '',
  name: '',
  dataSourceId: null as number | null,
  category: '',
  description: '',
  sqlContent: '',
  outputType: 0
})

const dsOptions = ref<{ label: string; value: number }[]>([])
const params = ref<any[]>([])
const editorRef = ref<InstanceType<typeof SqlEditor> | null>(null)
const activeTab = ref('params')

// 上下分栏：拖动中间的分隔条调整 SQL 区域高度，腾出空间看下面的 Excel 样式
const sqlPaneHeight = ref(Math.max(200, Math.min(560, window.innerHeight - 500)))
const editorHeight = computed(() => `${Math.max(150, sqlPaneHeight.value - 40)}px`)

// 下方面板高度显式计算：不依赖 flex 高度链，确保内容超出时一定出现滚动条
const resizerRef = ref<HTMLElement | null>(null)
const bottomPaneRef = ref<HTMLElement | null>(null)
const bottomPaneHeight = ref(Math.max(180, window.innerHeight - 620))

function recalcBottomHeight() {
  const resizer = resizerRef.value
  const pane = bottomPaneRef.value
  if (!resizer || !pane) return
  const page = pane.closest('.editor-page') as HTMLElement | null
  const pageRect = page?.getBoundingClientRect()
  const bottomEdge = Math.min(window.innerHeight, pageRect ? pageRect.bottom : window.innerHeight)
  const top = resizer.getBoundingClientRect().bottom
  bottomPaneHeight.value = Math.max(120, Math.round(bottomEdge - top - 4))
}

function startResize(e: MouseEvent) {
  e.preventDefault()
  const startY = e.clientY
  const startH = sqlPaneHeight.value
  const minTop = 180
  const maxTop = Math.max(minTop, window.innerHeight - 440)

  const onMove = (ev: MouseEvent) => {
    const h = startH + ev.clientY - startY
    sqlPaneHeight.value = Math.min(Math.max(minTop, h), maxTop)
    recalcBottomHeight()
  }
  const onUp = () => {
    window.removeEventListener('mousemove', onMove)
    window.removeEventListener('mouseup', onUp)
    document.body.style.cursor = ''
    document.body.style.userSelect = ''
    localStorage.setItem('tpl-sql-pane-height', String(sqlPaneHeight.value))
    recalcBottomHeight()
  }

  document.body.style.cursor = 'row-resize'
  document.body.style.userSelect = 'none'
  window.addEventListener('mousemove', onMove)
  window.addEventListener('mouseup', onUp)
}
const dark = computed(() => auth.dark)

// 元数据
const metaLoading = ref(false)
const meta = ref<MetadataTree | null>(null)
const metaFilter = ref('')

const filteredTables = computed(() => {
  if (!meta.value) return []
  const kw = metaFilter.value.trim().toLowerCase()
  if (!kw) return meta.value.tables
  return meta.value.tables.filter(
    (t) => t.name.toLowerCase().includes(kw) || t.columns.some((c) => c.name.toLowerCase().includes(kw))
  )
})

// 提供给 SQL 编辑器的补全数据：表、字段（带注释）、视图、函数、存储过程
const editorSchema = computed(() => {
  if (!meta.value) return null
  return {
    tables: meta.value.tables.map((t) => ({
      name: t.name,
      columns: t.columns.map((c) => ({ name: c.name, dataType: c.dataType, comment: c.comment }))
    })),
    viewTables: (meta.value.viewTables || []).map((t) => ({
      name: t.name,
      columns: t.columns.map((c) => ({ name: c.name, dataType: c.dataType, comment: c.comment }))
    })),
    views: meta.value.views || [],
    functions: meta.value.functions || [],
    procedures: meta.value.procedures || []
  }
})

// 表默认折叠，点击表名展开字段；搜索时自动展开命中的表
const expandedTables = ref<Record<string, boolean>>({})
const showViews = ref(false)
const showFunctions = ref(false)
const showProcedures = ref(false)

function isExpanded(name: string) {
  return !!expandedTables.value[name] || !!metaFilter.value.trim()
}

function toggleTable(name: string) {
  expandedTables.value[name] = !isExpanded(name)
}

// 预览
const previewing = ref(false)
const preview = ref<ReportResult | null>(null)

// AI
const showAi = ref(false)
const aiLoading = ref(false)
const aiPrompt = ref('')
const aiTables = ref<string[]>([])
const aiResult = ref<any>(null)

// Excel 样式
const sheetCfg = ref({
  showTitle: true,
  titleFontSize: 16,
  headerColorHex: '#2F5CFF',
  freezeHeader: true,
  alternatingRows: true,
  autoFilter: true,
  showSummary: false,
  summaryLabel: '合计',
  summaryBold: true,
  summaryBackColor: '#F0F3F8',
  showPageNumber: true,
  orientation: 'Landscape',
  paperSize: 'A4',
  groupBy: null as string | null,
  groupSubtotal: false,
  groupSubtotalLabel: '小计'
})

// 运行保护与缓存
const runCfg = ref({
  timeoutSeconds: 120,
  maxRows: 100000,
  cacheSeconds: 0,
  pagingMode: 'Client',
  isPublic: true
})

// 图表配置
const chartCfg = ref<ChartConfig>({
  type: 'bar',
  title: '',
  dimension: '',
  measures: [],
  horizontal: false,
  stack: false,
  smooth: true,
  showLegend: true
})

const CHART_TYPES = [
  { label: '柱状图', value: 'bar' },
  { label: '折线图', value: 'line' },
  { label: '面积图', value: 'area' },
  { label: '饼图', value: 'pie' },
  { label: '散点图', value: 'scatter' }
]
const chartFieldOptions = computed(() => {
  const set = new Set<string>()
  for (const c of preview.value?.columns || []) set.add(c)
  for (const c of columnLabels.value) if (c.field?.trim()) set.add(c.field.trim())
  return [...set].map((f) => ({ label: f, value: f }))
})

// 参数控件配置弹窗
const CONTROL_TYPES = [
  { label: '文本输入', value: 'input' },
  { label: '数字输入', value: 'number' },
  { label: '下拉单选', value: 'select' },
  { label: '下拉多选（IN）', value: 'multi' },
  { label: '日期', value: 'date' },
  { label: '日期时间', value: 'datetime' },
  { label: '开关', value: 'switch' }
]
const showParamCfg = ref(false)
const editingParam = ref<any>(null)
const paramCfg = ref({
  displayName: '', controlType: 'input', optionsJson: '', optionsSql: '', description: ''
})

function openParamCfg(row: any) {
  editingParam.value = row
  paramCfg.value = {
    displayName: row.displayName || '',
    controlType: row.controlType || 'input',
    optionsJson: row.optionsJson || '',
    optionsSql: row.optionsSql || '',
    description: row.description || ''
  }
  showParamCfg.value = true
}

function applyParamCfg() {
  const row = editingParam.value
  if (!row) return
  row.displayName = paramCfg.value.displayName || ''
  row.controlType = paramCfg.value.controlType
  row.optionsJson = paramCfg.value.optionsJson || ''
  row.optionsSql = paramCfg.value.optionsSql || ''
  row.description = paramCfg.value.description || ''
  showParamCfg.value = false
  message.success('参数设置已更新，保存模板后生效')
}

// 版本历史
const versions = ref<any[]>([])
const loadingVersions = ref(false)

async function loadVersions() {
  if (!savedId.value) return
  loadingVersions.value = true
  try {
    versions.value = await api.get<any[]>(`/templates/${savedId.value}/versions`)
  } catch (e: any) {
    message.error(e.message)
  } finally {
    loadingVersions.value = false
  }
}

async function rollbackVersion(v: any) {
  if (!savedId.value) return
  if (!window.confirm(`确定回滚到 v${v.version} 吗？当前内容会保存为新版本，可再次回滚。`)) return
  try {
    await api.post(`/templates/${savedId.value}/rollback/${v.id}`, {})
    message.success(`已回滚到 v${v.version}`)
    location.reload()
  } catch (e: any) {
    message.error(e.message)
  }
}

async function clearCache() {
  if (!savedId.value) return
  try {
    await api.post(`/reports/cache/clear/${savedId.value}`, {})
    message.success('缓存已清空，下次执行将重新查库')
  } catch (e: any) {
    message.error(e.message)
  }
}

// 多 Sheet 导出配置：每个 Sheet 可有独立 SQL / 标题 / 副标题 / 表尾备注
interface SheetItem {
  name: string
  title: string
  subTitle: string
  footers: string
  /** 表尾备注对齐：left / center / right */
  footerAlign: string
  sql: string
  metaSql: string
  /** 是否开启动态拆分（按字段值生成多个 Sheet） */
  dynamic: boolean
  /** 动态拆分依据的字段 */
  splitByField: string
}
const sheetList = ref<SheetItem[]>([])

// 列设置：标题 + 合计方式 + 列级样式（加粗 / 字体色 / 背景色 / 字号 / 对齐 / 格式 / 宽度）
interface ColumnCfg {
  field: string
  title: string
  width?: number | null
  align?: string | null
  format?: string | null
  summary?: string | null
  bold?: boolean
  fontColor?: string | null
  backColor?: string | null
  fontSize?: number | null
  mergeSame?: boolean
  // 条件格式（单元格高亮）
  conditionOp?: string | null
  conditionValue?: string | null
  conditionValue2?: string | null
  conditionBackColor?: string | null
  conditionFontColor?: string | null
  conditionBold?: boolean
  /** 界面上是否展开编辑（不保存到模板） */
  _expanded?: boolean
}
const columnLabels = ref<ColumnCfg[]>([])

const SUMMARY_OPTIONS = [
  { label: '不合计', value: '' },
  { label: '求和', value: 'sum' },
  { label: '平均值', value: 'avg' },
  { label: '计数', value: 'count' }
]
const ALIGN_OPTIONS = [
  { label: '默认', value: '' },
  { label: '左对齐', value: 'left' },
  { label: '居中', value: 'center' },
  { label: '右对齐', value: 'right' }
]
const CONDITION_OPS = [
  { label: '大于', value: 'gt' },
  { label: '大于等于', value: 'gte' },
  { label: '小于', value: 'lt' },
  { label: '小于等于', value: 'lte' },
  { label: '等于', value: 'eq' },
  { label: '不等于', value: 'ne' },
  { label: '介于（含）', value: 'between' },
  { label: '包含文本', value: 'contains' }
]

function addSheet() {
  sheetList.value.push({
    name: `Sheet${sheetList.value.length + 1}`,
    title: form.value.name,
    subTitle: '导出时间：{date}　模板：{template}',
    footers: '',
    footerAlign: 'left',
    sql: '',
    metaSql: '',
    dynamic: false,
    splitByField: ''
  })
}

function removeSheet(i: number) {
  sheetList.value.splice(i, 1)
  if (!sheetList.value.length) addSheet()
}

// ===== Excel 占位符（{xxx}）：导出时替换为真实值，界面上给说明 + 可点击插入 + 实时预览 =====
const PLACEHOLDERS = [
  { token: '{date}', label: '当前时间', desc: '导出那一刻的日期时间，例如 2026-12-03 14:30:00' },
  { token: '{user}', label: '当前用户', desc: '当前登录人的姓名，例如 张三' },
  { token: '{template}', label: '模板名称', desc: '本报表模板的名称' },
  { token: '{param.StartDate}', label: '参数值', desc: '取你在「参数」里定义的 @StartDate 的默认值或执行时传入的值。把 StartDate 换成你的参数名即可。' },
  { token: '{meta.字段名}', label: '元信息列', desc: '取「元信息 SQL」查出来的第一行里某列的值。例如元信息 SQL 写 SELECT MAX(order_date) AS max_date ...，这里就用 {meta.max_date}' },
  { token: '{字段名}', label: '数据首行列', desc: '取本 Sheet 数据第一行里某列的值' }
]

const focusTarget = ref<{ i: number; field: 'title' | 'subTitle' | 'footers' } | null>(null)
function setFocus(i: number, field: 'title' | 'subTitle' | 'footers') {
  focusTarget.value = { i, field }
}
function insertToken(token: string) {
  const t = focusTarget.value
  if (!t) {
    message.warning('请先点击「标题 / 副标题 / 表尾」的输入框，再点这里插入')
    return
  }
  const s = sheetList.value[t.i]
  if (!s) return
  s[t.field] = (s[t.field] || '') + token
}

/** 客户端实时渲染：能立即算出的占位符直接替换，需要查库的标记为「运行后填充」 */
function renderPreview(text: string): string {
  if (!text) return ''
  const u = (auth as any).user
  const userName = u?.displayName || u?.username || u?.name || '当前用户'
  return text
    .replace(/\{param[:.]([A-Za-z0-9_]+)\}/g, (_, k: string) => {
      const p = params.value.find(
        (x: any) => (x.paramName || '').replace(/^@/, '').toLowerCase() === k.toLowerCase()
      )
      return p?.defaultValue ? String(p.defaultValue) : `【参数 ${k} 未填默认值，执行时填】`
    })
    .replace(/\{date\}/gi, new Date().toLocaleString('zh-CN'))
    .replace(/\{user\}/gi, userName)
    .replace(/\{template\}/gi, form.value.name || '(模板名称)')
    .replace(/\{(meta|row)\.([A-Za-z0-9_]+)\}/g, (_m, _t, k: string) => `【运行后查库填充:${k}】`)
    .replace(/\{([A-Za-z0-9_]+)\}/g, (_m, k: string) => `【运行后填充:${k}】`)
}

function renderFooters(text: string): string[] {
  return (text || '').split(/\r?\n/).filter((l) => l.trim()).map((l) => renderPreview(l))
}

function makeColumn(field = '', title = ''): ColumnCfg {
  return {
    field, title, width: null, align: '', format: '', summary: '',
    bold: false, fontColor: null, backColor: null, fontSize: null, mergeSame: false,
    conditionOp: '', conditionValue: '', conditionValue2: '',
    conditionBackColor: null, conditionFontColor: null, conditionBold: false,
    _expanded: false
  }
}

function addLabel() {
  const c = makeColumn()
  c._expanded = true
  columnLabels.value.push(c)
}

// 列多时一键收起/展开（收起只显示标题和字段名）
function toggleAllCols() {
  const expand = columnLabels.value.some((c) => !c._expanded)
  columnLabels.value.forEach((c) => (c._expanded = expand))
}

/**
 * 按 SELECT 的输出列匹配字段注释，生成中文列头。
 * 关键：SQL 常写 si."StockCode" AS stock_in_code，结果列名是别名 stock_in_code，
 * 必须把别名和原字段注释对应起来，否则导出时匹配不上、退回英文列名。
 */
function autoFillLabels() {
  if (!meta.value) return

  // 表名 / 表别名 → 该表字段注释
  const tableCols = new Map<string, Map<string, string>>()
  // 字段名 → 该名字在各表中出现过的注释集合（用于无表别名的场景）
  const allCols = new Map<string, Set<string>>()
  for (const t of meta.value.tables || []) {
    const m = new Map<string, string>()
    for (const c of t.columns || []) {
      const key = (c.name || '').toLowerCase()
      if (!key) continue
      if (!c.comment) continue
      m.set(key, c.comment)
      if (!allCols.has(key)) allCols.set(key, new Set())
      allCols.get(key)!.add(c.comment)
    }
    tableCols.set(t.name.toLowerCase(), m)
  }

  const sql = form.value.sqlContent

  // FROM / JOIN 的 表名与别名映射
  const aliasToTable = new Map<string, string>()
  const keywords = new Set([
    'where', 'left', 'right', 'inner', 'outer', 'full', 'cross', 'join', 'on',
    'group', 'order', 'limit', 'union', 'having', 'as', 'and', 'or'
  ])
  const reJoin =
    /\b(?:from|join)\s+(?:"([^"]+)"|`([^`]+)`|\[([^\]]+)\]|([A-Za-z_][\w$]*))(?:\s+(?:as\s+)?(?:"([^"]+)"|`([^`]+)`|\[([^\]]+)\]|([A-Za-z_][\w$]*)))?/gi
  let mj: RegExpExecArray | null
  while ((mj = reJoin.exec(sql))) {
    const table = (mj[1] || mj[2] || mj[3] || mj[4] || '').toLowerCase()
    if (!table) continue
    aliasToTable.set(table, table)
    const rawAlias = mj[5] || mj[6] || mj[7] || mj[8] || ''
    if (rawAlias && !keywords.has(rawAlias.toLowerCase()))
      aliasToTable.set(rawAlias.toLowerCase(), table)
  }

  // 取出 SELECT 与 FROM 之间的列清单（按括号深度切逗号，避免拆开函数参数）
  const sel = sql.match(/select\s+([\s\S]*?)\s+from\s/i)
  if (!sel) {
    message.warning('没有识别到 SELECT ... FROM 结构')
    return
  }
  let body = sel[1].trim().replace(/^distinct\s+/i, '')
  const items: string[] = []
  let depth = 0
  let cur = ''
  for (const ch of body) {
    if (ch === '(') depth++
    if (ch === ')') depth--
    if (ch === ',' && depth === 0) {
      items.push(cur)
      cur = ''
    } else cur += ch
  }
  if (cur.trim()) items.push(cur)

  const ident = `"([^"]+)"|\\\`([^\\\`]+)\\\`|\\[([^\\]]+)\\]|([A-Za-z_][\\w$]*)`
  const reQualified = new RegExp(`^(${ident})\\s*\\.\\s*(${ident})$`)
  const reBare = new RegExp(`^(${ident})$`)

  const commentOf = (table: string | undefined, col: string): string => {
    const c = col.toLowerCase()
    if (table) {
      const m = tableCols.get(table) || tableCols.get(table.toLowerCase())
      if (m?.has(c)) return m.get(c)!
    }
    const set = allCols.get(c)
    return set && set.size === 1 ? [...set][0] : ''
  }

  const existing = new Map(columnLabels.value.map((r) => [r.field.toLowerCase(), r]))
  let filled = 0
  let matched = 0
  const outputFields = new Set<string>()

  for (const raw of items) {
    let expr = raw.trim()
    let alias = ''
    const am = new RegExp(`\\s+as\\s+(${ident})\\s*$`, 'i').exec(expr)
    if (am) {
      alias = am[2] || am[3] || am[4] || am[5] || ''
      expr = expr.slice(0, am.index).trim()
    }

    let qualifier = ''
    let base = ''
    const qm = reQualified.exec(expr)
    if (qm) {
      qualifier = qm[2] || qm[3] || qm[4] || qm[5] || ''
      base = qm[7] || qm[8] || qm[9] || qm[10] || ''
    } else if (!/\(/.test(expr)) {
      const bm = reBare.exec(expr)
      base = bm ? (bm[2] || bm[3] || bm[4] || bm[5] || '') : ''
    }

    // 先记下这张 SQL 的所有输出列，稍后用它清理已经对不上的旧条目
    if (alias) outputFields.add(alias.toLowerCase())
    else if (base) outputFields.add(base.toLowerCase())

    // 函数 / 运算表达式没有直接对应的字段注释
    if (!base || /\(/.test(expr)) continue
    if (!alias) alias = base

    const table = qualifier ? aliasToTable.get(qualifier.toLowerCase()) : undefined
    const comment = commentOf(table, base)
    if (!comment) continue

    matched++
    const key = alias.toLowerCase()
    const hit = existing.get(key)
    if (hit) {
      if (!hit.title) {
        hit.title = comment
        filled++
      }
    } else {
      columnLabels.value.push(makeColumn(alias, comment))
      existing.set(key, columnLabels.value[columnLabels.value.length - 1])
      filled++
    }
  }

  // 删掉不在本次 SELECT 输出里的旧条目（例如之前按原始字段名误加的那些）
  if (outputFields.size > 0)
    columnLabels.value = columnLabels.value.filter((r) => outputFields.has(r.field.toLowerCase()))

  message.success(
    matched ? `已按 SELECT 输出列匹配 ${matched} 个中文列标题` : 'SELECT 输出列中没有匹配到带注释的字段'
  )
}

// ===== Excel 导出效果预览 =====
const exportPreview = ref<any[]>([])
const showExportPreview = ref(false)
const exportPreviewLoading = ref(false)

async function previewExport() {
  if (!form.value.dataSourceId) return message.warning('请先选择数据源')
  if (!form.value.sqlContent.trim()) return message.warning('请先填写 SQL')

  exportPreviewLoading.value = true
  try {
    const paramMap: Record<string, any> = {}
    for (const p of params.value) {
      paramMap[p.paramName.replace(/^@/, '')] = p.defaultValue || null
    }
    const r = await api.post<{ sheets: any[] }>('/reports/export-preview', {
      dataSourceId: form.value.dataSourceId,
      sqlContent: form.value.sqlContent,
      sheetConfigs: buildSheetConfigs(),
      templateName: form.value.name || '报表',
      parameters: paramMap,
      parameterTypes: buildParamTypes(),
      maxRows: 50
    }, { timeout: 180000 })
    exportPreview.value = r.sheets || []
    showExportPreview.value = true
  } catch (e: any) {
    message.error(e?.response?.data?.message || e?.message || '预览失败')
  } finally {
    exportPreviewLoading.value = false
  }
}

function fmtCell(v: any) {
  if (v === null || v === undefined) return ''
  if (typeof v === 'object') return JSON.stringify(v)
  return String(v)
}

/** 预览合计行：按字段取合计值（导出文件里的合计由后端公式计算） */
function summaryText(s: any, field: string): string {
  return (s.summary || []).find((x: any) => x.field === field)?.text || ''
}

const dsType = computed(() => {
  const ds = dsOptions.value.find((d) => d.value === form.value.dataSourceId)
  return ds ? '' : ''
})

async function loadDataSources() {
  try {
    const r = await api.get<PagedResponse<DataSourceItem>>('/datasources', { pageIndex: 1, pageSize: 200 })
    dsOptions.value = r.items.map((d) => ({ label: `${d.name} (${DB_TYPES.find((t) => t.value === d.dbType)?.label})`, value: d.id }))
    if (!form.value.dataSourceId && dsOptions.value.length) form.value.dataSourceId = dsOptions.value[0].value
  } catch (e: any) {
    message.error(e.message)
  }
}

async function loadMeta() {
  if (!form.value.dataSourceId) {
    meta.value = null
    return
  }
  metaLoading.value = true
  try {
    meta.value = await api.get<MetadataTree>(`/datasources/${form.value.dataSourceId}/metadata`)
  } catch {
    meta.value = null
  } finally {
    metaLoading.value = false
  }
}

async function loadTemplate() {
  if (isNew.value) {
    form.value.code = 'TPL_' + Date.now().toString().slice(-6)
    form.value.name = '未命名报表'
    return
  }
  loading.value = true
  try {
    const t: TemplateDetail = await api.get<TemplateDetail>(`/templates/${templateId.value}`)
    form.value.code = t.code
    form.value.name = t.name
    form.value.dataSourceId = t.dataSourceId
    form.value.category = t.category || ''
    form.value.description = t.description || ''
    form.value.sqlContent = t.sqlContent
    form.value.outputType = t.outputType
    savedId.value = t.id

    params.value = t.parameters.map((p) => ({
      paramName: p.paramName,
      paramType: p.paramType,
      sourceType: p.sourceType,
      defaultValue: p.defaultValue ?? '',
      fixedValue: p.fixedValue ?? '',
      isRequired: p.isRequired,
      description: p.description ?? '',
      displayName: p.displayName ?? '',
      controlType: p.controlType || 'input',
      optionsJson: p.optionsJson ?? '',
      optionsSql: p.optionsSql ?? ''
    }))

    if (t.sheetConfigs) {
      try {
        const cfg = JSON.parse(t.sheetConfigs)
        const sheets = cfg.sheets || []
        const s = sheets[0]
        if (s) {
          sheetCfg.value = {
            showTitle: s.showTitle ?? true,
            titleFontSize: s.titleFontSize ?? 16,
            headerColorHex: s.headerColorHex ?? '#2F5CFF',
            freezeHeader: s.freezeHeader ?? true,
            alternatingRows: s.alternatingRows ?? true,
            autoFilter: s.autoFilter ?? true,
            showSummary: s.showSummary ?? false,
            summaryLabel: s.summaryLabel ?? '合计',
            summaryBold: s.summaryBold ?? true,
            summaryBackColor: s.summaryBackColorHex ?? '#F0F3F8',
            showPageNumber: s.showPageNumber ?? true,
            orientation: s.orientation ?? 'Landscape',
            paperSize: s.paperSize ?? 'A4',
            groupBy: s.groupBy ?? null,
            groupSubtotal: !!s.groupSubtotal,
            groupSubtotalLabel: s.groupSubtotalLabel ?? '小计'
          }
        }
        sheetList.value = sheets.map((x: any) => ({
          name: x.name ?? '',
          title: x.title ?? '',
          subTitle: x.subTitleTemplate ?? '导出时间：{date}　模板：{template}',
          footers: Array.isArray(x.footers) ? x.footers.join('\n') : '',
          footerAlign: x.footerAlign ?? 'left',
          sql: x.sql ?? '',
          metaSql: x.metaSql ?? '',
          dynamic: !!x.splitByField,
          splitByField: x.splitByField ?? ''
        }))
        if (!sheetList.value.length) addSheet()
        columnLabels.value = (s?.columns || []).map((c: any) => ({
          field: c.field ?? '',
          title: c.title ?? '',
          width: c.width ?? null,
          align: c.align ?? '',
          format: c.format ?? '',
          summary: c.summary ?? '',
          bold: !!c.bold,
          fontColor: c.fontColor || null,
          backColor: c.backColor || null,
          fontSize: c.fontSize ?? null,
          mergeSame: !!c.mergeSame,
          conditionOp: c.conditions?.[0]?.op ?? '',
          conditionValue: c.conditions?.[0]?.value ?? '',
          conditionValue2: c.conditions?.[0]?.value2 ?? '',
          conditionBackColor: c.conditions?.[0]?.backColor ?? null,
          conditionFontColor: c.conditions?.[0]?.fontColor ?? null,
          conditionBold: !!c.conditions?.[0]?.bold
        }))
      } catch { /* ignore */ }
    }

    runCfg.value = {
      timeoutSeconds: t.timeoutSeconds ?? 120,
      maxRows: t.maxRows ?? 100000,
      cacheSeconds: t.cacheSeconds ?? 0,
      pagingMode: t.pagingMode || 'Client',
      isPublic: t.isPublic !== false
    }
    if (t.chartConfig) {
      try {
        const c = JSON.parse(t.chartConfig)
        if (c && c.dimension) chartCfg.value = { ...chartCfg.value, ...c }
      } catch { /* ignore */ }
    }

    await loadMeta()
  } catch (e: any) {
    message.error(e.message)
  } finally {
    loading.value = false
  }
}

onMounted(async () => {
  const savedHeight = Number(localStorage.getItem('tpl-sql-pane-height'))
  if (savedHeight > 120) sqlPaneHeight.value = savedHeight

  await loadDataSources()
  await loadTemplate()
  // 新建模板时也保留一张 Sheet 卡片，动态拆分开关才有地方勾
  if (!sheetList.value.length) addSheet()
  syncParamsFromSql(true)

  await nextTick()
  recalcBottomHeight()
  window.addEventListener('resize', recalcBottomHeight)
})

onUnmounted(() => window.removeEventListener('resize', recalcBottomHeight))

watch(
  () => form.value.dataSourceId,
  () => loadMeta()
)

/**
 * 去掉字符串常量与注释，避免把 'a@b.com' 里的 @b 误识别成参数。
 * 与后端 SqlParamExtractor 的扫描规则保持一致。
 */
function stripSqlLiterals(sql: string): string {
  let out = ''
  let i = 0
  while (i < sql.length) {
    const c = sql[i]
    if (c === "'" || c === '"' || c === '`') {
      const quote = c
      out += ' '
      i++
      while (i < sql.length) {
        if (sql[i] === quote) {
          if (quote === "'" && sql[i + 1] === "'") { i += 2; continue }
          i++
          break
        }
        i++
      }
      continue
    }
    if (c === '-' && sql[i + 1] === '-') {
      while (i < sql.length && sql[i] !== '\n') i++
      continue
    }
    if (c === '/' && sql[i + 1] === '*') {
      i += 2
      while (i + 1 < sql.length && !(sql[i] === '*' && sql[i + 1] === '/')) i++
      i = Math.min(sql.length, i + 2)
      continue
    }
    out += c
    i++
  }
  return out
}

/** 从 SQL 中提取 @参数，与已有配置合并（保留用户已填的类型/默认值） */
function syncParamsFromSql(silent = false) {
  const sql = stripSqlLiterals(form.value.sqlContent || '')
  const found = new Set<string>()
  const re = /(?<![@a-zA-Z0-9_])@([a-zA-Z_][a-zA-Z0-9_]*)/g
  let m: RegExpExecArray | null
  while ((m = re.exec(sql)) !== null) found.add('@' + m[1])

  const existing = new Map(params.value.map((p) => [p.paramName, p]))
  const next: any[] = []

  for (const name of found) {
    if (existing.has(name)) {
      next.push(existing.get(name))
    } else {
      // 智能猜测日期参数
      const isDate = /date|time|day|month|year|start|end|from|to/i.test(name)
      next.push({
        paramName: name,
        paramType: isDate ? 5 : 0,
        sourceType: 0,
        defaultValue: isDate ? new Date().toISOString().slice(0, 10) : '',
        fixedValue: '',
        isRequired: true,
        description: ''
      })
    }
  }
  params.value = next

  if (!silent && found.size !== next.length) {
    message.info(`已同步 ${next.length} 个参数`)
  }
}

/** SQL 中出现过的 @参数名 */
const sqlParamNames = computed(() => {
  const found = new Set<string>()
  const re = /(?<![@a-zA-Z0-9_])@([a-zA-Z_][a-zA-Z0-9_]*)/g
  const sql = stripSqlLiterals(form.value.sqlContent || '')
  let m: RegExpExecArray | null
  while ((m = re.exec(sql)) !== null) found.add('@' + m[1])
  return [...found]
})

/** SQL 里有、但参数表里还没同步的 */
const missingInParams = computed(() =>
  sqlParamNames.value.filter((n) => !params.value.some((p) => p.paramName === n))
)

function insertAtCursor(text: string) {
  editorRef.value?.insertText(text)
  editorRef.value?.focus()
}

function insertIdentifierAtCursor(name: string) {
  editorRef.value?.insertIdentifier(name)
  editorRef.value?.focus()
}

function buildSheetConfigs() {
  const base = {
    showSubTitle: true,
    titleFontSize: sheetCfg.value.titleFontSize || 16,
    freezeHeader: sheetCfg.value.freezeHeader,
    alternatingRows: sheetCfg.value.alternatingRows,
    autoFilter: sheetCfg.value.autoFilter,
    showSummary: sheetCfg.value.showSummary,
    summaryLabel: sheetCfg.value.summaryLabel || '合计',
    summaryBold: sheetCfg.value.summaryBold,
    summaryBackColorHex: sheetCfg.value.summaryBackColor || '#F0F3F8',
    showPageNumber: sheetCfg.value.showPageNumber,
    autoWidth: true,
    orientation: sheetCfg.value.orientation,
    paperSize: sheetCfg.value.paperSize,
    headerColorHex: sheetCfg.value.headerColorHex || '#2F5CFF',
    groupBy: sheetCfg.value.groupBy || undefined,
    groupSubtotal: sheetCfg.value.groupSubtotal || undefined,
    groupSubtotalLabel: sheetCfg.value.groupSubtotalLabel || '小计'
  }

  const labels = columnLabels.value
    .filter((c) => c.field.trim())
    .map((c) => ({
      field: c.field.trim(),
      title: c.title.trim() || undefined,
      width: c.width || undefined,
      align: c.align || undefined,
      format: c.format?.trim() || undefined,
      summary: c.summary || undefined,
      bold: c.bold || undefined,
      fontColor: c.fontColor || undefined,
      backColor: c.backColor || undefined,
      fontSize: c.fontSize || undefined,
      mergeSame: c.mergeSame || undefined,
      conditions: c.conditionOp
        ? [{
            op: c.conditionOp,
            value: c.conditionValue || undefined,
            value2: c.conditionValue2 || undefined,
            backColor: c.conditionBackColor || undefined,
            fontColor: c.conditionFontColor || undefined,
            bold: c.conditionBold || undefined
          }]
        : undefined
    }))

  const items = sheetList.value.length
    ? sheetList.value
    : [{
        name: (form.value.code || 'REPORT').slice(0, 31),
        title: form.value.name,
        subTitle: '导出时间：{date}　模板：{template}',
        footers: '',
        footerAlign: 'left',
        sql: '',
        metaSql: '',
        dynamic: false,
        splitByField: ''
      }]

  return JSON.stringify({
    sheets: items.map((s, i) => ({
      ...base,
      name: s.name || form.value.code || 'REPORT',
      title: s.title || form.value.name,
      // 第一个 Sheet 复用上方的样式开关，其余默认显示标题
      showTitle: i === 0 ? sheetCfg.value.showTitle : true,
      subTitleTemplate: s.subTitle || '导出时间：{date}　模板：{template}',
      footers: s.footers.split('\n').map((x) => x.trim()).filter(Boolean),
      footerAlign: s.footerAlign || 'left',
      sql: s.sql.trim() || null,
      metaSql: s.metaSql.trim() || null,
      splitByField: s.dynamic ? (s.splitByField?.trim() || null) : null,
      splitMax: 50,
      // 页签名/页标题直接用卡片里填的内容作为模板，{value} 会被替换成分组值，
      // 其他占位符（如 {school_name}）由导出时按该组数据解析
      splitNameTemplate: s.dynamic ? (s.name?.trim() || null) : null,
      splitTitleTemplate: s.dynamic ? (s.title?.trim() || null) : null,
      columns: i === 0 ? labels : []
    }))
  })
}

async function save() {
  if (!form.value.code.trim()) return message.warning('请填写模板编码')
  if (!form.value.name.trim()) return message.warning('请填写模板名称')
  if (!form.value.dataSourceId) return message.warning('请选择数据源')
  if (!form.value.sqlContent.trim()) return message.warning('请填写 SQL')

  // 保存前按 SQL 自动同步参数，避免手写 @参数 后执行时报“必须声明变量”
  syncParamsFromSql(true)

  saving.value = true
  try {
    const body = {
      id: savedId.value || null,
      code: form.value.code,
      name: form.value.name,
      dataSourceId: form.value.dataSourceId,
      sqlContent: form.value.sqlContent,
      description: form.value.description,
      category: form.value.category,
      outputType: form.value.outputType,
      sheetConfigs: buildSheetConfigs(),
      chartConfig: chartCfg.value.dimension && chartCfg.value.measures.length
        ? JSON.stringify(chartCfg.value)
        : null,
      timeoutSeconds: runCfg.value.timeoutSeconds,
      maxRows: runCfg.value.maxRows,
      cacheSeconds: runCfg.value.cacheSeconds,
      pagingMode: runCfg.value.pagingMode,
      isPublic: runCfg.value.isPublic,
      changeSummary: '编辑保存',
      parameters: params.value.map((p) => ({
        paramName: p.paramName,
        paramType: p.paramType,
        sourceType: p.sourceType,
        defaultValue: p.defaultValue || null,
        fixedValue: p.fixedValue || null,
        isRequired: p.isRequired,
        description: p.description || null,
        displayName: p.displayName || null,
        controlType: p.controlType || 'input',
        optionsJson: p.optionsJson || null,
        optionsSql: p.optionsSql || null
      }))
    }
    const r = await api.post<{ id: number; code: string }>('/templates', body)
    savedId.value = r.id
    message.success('已保存')
    if (isNew.value) router.replace(`/templates/${r.id}`)
  } catch (e: any) {
    message.error(e.message)
  } finally {
    saving.value = false
  }
}

function buildParamValues() {
  const values: Record<string, any> = {}
  for (const p of params.value) {
    if (p.sourceType === 2) continue // 上下文参数由后端解析
    const v = p.defaultValue !== '' && p.defaultValue != null ? p.defaultValue : p.fixedValue
    if (v !== '' && v != null) values[p.paramName] = v
  }
  return values
}

// 预览也要按参数类型绑定（如 guid → uuid 列），否则后端按文本传参会报 uuid = text
const PARAM_TYPE_NAMES = ['String', 'Int', 'Long', 'Decimal', 'DateTime', 'DateOnly', 'Bool', 'Guid']
function buildParamTypes() {
  const types: Record<string, string> = {}
  for (const p of params.value) {
    if (p.sourceType === 2) continue
    types[p.paramName.replace(/^@/, '')] = PARAM_TYPE_NAMES[p.paramType] ?? 'String'
  }
  return types
}

async function doPreview() {
  if (!form.value.dataSourceId) return message.warning('请选择数据源')
  if (!form.value.sqlContent.trim()) return message.warning('请填写 SQL')

  syncParamsFromSql(true)
  previewing.value = true
  preview.value = null
  try {
    const r = await api.post<any>('/templates/preview-sql', {
      dataSourceId: form.value.dataSourceId,
      sql: form.value.sqlContent,
      parameters: buildParamValues(),
      parameterTypes: buildParamTypes(),
      maxRows: 100
    })
    preview.value = {
      templateCode: form.value.code,
      templateName: form.value.name,
      executionTimeMs: r.executionTimeMs,
      columns: r.columns,
      rows: r.rows,
      totalCount: r.totalRows,
      paginated: false
    }
    activeTab.value = 'preview'
    message.success(`预览成功：${r.totalRows} 行 / ${r.executionTimeMs}ms`)
  } catch (e: any) {
    message.error(e?.response?.data?.message || e?.message || '预览失败')
  } finally {
    previewing.value = false
  }
}

async function runReport() {
  if (!savedId.value) {
    message.warning('请先保存模板')
    return
  }
  router.push(`/run/${savedId.value}`)
}

// ------- AI -------
function openAi() {
  showAi.value = true
  // 打开时若还没加载元数据，自动拉一次，避免「限定表」下拉为空
  if (form.value.dataSourceId && !meta.value) loadMeta()
}

async function doAiGenerate() {
  if (!form.value.dataSourceId) return message.warning('请先选择数据源')
  if (!aiPrompt.value.trim()) return message.warning('请描述你的报表需求')

  aiLoading.value = true
  aiResult.value = null
  try {
    const r = await api.post<any>('/ai/generate-template', {
      dataSourceId: form.value.dataSourceId,
      description: aiPrompt.value,
      tableNames: aiTables.value.length ? aiTables.value : null
    }, { timeout: 360000 })
    aiResult.value = r
  } catch (e: any) {
    message.error(e.message)
  } finally {
    aiLoading.value = false
  }
}

function applyAiResult() {
  if (!aiResult.value) return
  form.value.sqlContent = aiResult.value.sql
  if (aiResult.value.suggestedName) form.value.name = aiResult.value.suggestedName
  if (aiResult.value.suggestedCode) form.value.code = aiResult.value.suggestedCode.toUpperCase().replace(/[^A-Z0-9_]/g, '_')
  showAi.value = false
  nextTick(() => syncParamsFromSql(true))
  message.success('已应用 AI 生成的 SQL')
}

// ------- 参数表格 -------
const paramColumns: DataTableColumns<any> = [
  {
    title: '参数',
    key: 'paramName',
    width: 150,
    render: (row) => h('code', { class: 'mono', style: 'color:#C2255C;font-weight:600' }, row.paramName)
  },
  {
    title: '显示名',
    key: 'displayName',
    width: 130,
    render: (row) =>
      h(NInput, {
        value: row.displayName,
        size: 'small',
        placeholder: '如 开始日期',
        onUpdateValue: (v: string) => (row.displayName = v)
      })
  },
  {
    title: '控件',
    key: 'controlType',
    width: 140,
    render: (row) =>
      h(NSelect, {
        value: row.controlType || 'input',
        options: CONTROL_TYPES,
        size: 'small',
        onUpdateValue: (v: string) => (row.controlType = v)
      })
  },
  {
    title: '类型',
    key: 'paramType',
    width: 130,
    render: (row) =>
      h(NSelect, {
        value: row.paramType,
        options: PARAM_TYPES,
        size: 'small',
        onUpdateValue: (v: number) => (row.paramType = v)
      })
  },
  {
    title: '来源',
    key: 'sourceType',
    width: 130,
    render: (row) =>
      h(NSelect, {
        value: row.sourceType,
        options: PARAM_SOURCES,
        size: 'small',
        onUpdateValue: (v: number) => (row.sourceType = v)
      })
  },
  {
    title: '默认值 / 预览值',
    key: 'defaultValue',
    minWidth: 160,
    render: (row) =>
      h(NInput, {
        value: row.defaultValue,
        size: 'small',
        placeholder: '用于预览和默认执行',
        onUpdateValue: (v: string) => (row.defaultValue = v)
      })
  },
  {
    title: '固定值',
    key: 'fixedValue',
    width: 140,
    render: (row) =>
      h(NInput, {
        value: row.fixedValue,
        size: 'small',
        disabled: row.sourceType !== 1,
        placeholder: row.sourceType === 1 ? '固定值' : '—',
        onUpdateValue: (v: string) => (row.fixedValue = v)
      })
  },
  {
    title: '必填',
    key: 'isRequired',
    width: 70,
    render: (row) =>
      h(NSwitch, {
        value: row.isRequired,
        size: 'small',
        onUpdateValue: (v: boolean) => (row.isRequired = v)
      })
  },
  {
    title: '说明',
    key: 'description',
    minWidth: 140,
    render: (row) =>
      h(NInput, {
        value: row.description,
        size: 'small',
        placeholder: '可选',
        onUpdateValue: (v: string) => (row.description = v)
      })
  },
  {
    title: '',
    key: 'ops',
    width: 96,
    render: (row) =>
      h('div', { style: 'display:flex;gap:2px' }, [
        h(NButton, {
          size: 'tiny', quaternary: true,
          onClick: () => openParamCfg(row)
        }, { icon: () => h(NIcon, { component: SettingsOutline }) }),
        h(NButton, {
          size: 'tiny', quaternary: true, type: 'error',
          onClick: () => { params.value = params.value.filter((p) => p !== row) }
        }, { icon: () => h(NIcon, { component: TrashOutline }) })
      ])
  }
]

// ------- 预览表格 -------
const previewColumns = computed<DataTableColumns<any>>(() => {
  if (!preview.value) return []
  return preview.value.columns.map((c) => ({
    title: c,
    key: c,
    minWidth: 130,
    ellipsis: { tooltip: true },
    render: (row: any) => {
      const v = row[c]
      if (v === null || v === undefined) return h('span', { style: 'opacity:.3' }, 'NULL')
      return String(v)
    }
  }))
})
</script>

<template>
  <div class="editor-page">
    <!-- 顶部工具栏 -->
    <div class="toolbar">
      <div class="tb-left">
        <n-button quaternary circle size="small" @click="router.push('/templates')">
          <template #icon><n-icon :component="ArrowBackOutline" /></template>
        </n-button>
        <n-input v-model:value="form.name" placeholder="报表名称" class="name-input" />
        <n-input v-model:value="form.code" placeholder="模板编码" class="code-input" />
        <n-select
          v-model:value="form.dataSourceId"
          :options="dsOptions"
          placeholder="选择数据源"
          style="width: 210px"
          size="medium"
        />
        <n-input v-model:value="form.category" placeholder="分类（可选）" style="width: 130px" />
      </div>

      <div class="tb-right">
        <n-button size="small" :loading="previewing" @click="doPreview">
          <template #icon><n-icon :component="EyeOutline" /></template>
          预览
        </n-button>
        <n-button size="small" @click="openAi">
          <template #icon><n-icon :component="SparklesOutline" /></template>
          AI 生成
        </n-button>
        <n-button size="small" @click="runReport" :disabled="!savedId">
          <template #icon><n-icon :component="PlayCircleOutline" /></template>
          运行
        </n-button>
        <n-button type="primary" size="small" :loading="saving" @click="save">
          <template #icon><n-icon :component="SaveOutline" /></template>
          保存
        </n-button>
      </div>
    </div>

    <n-spin :show="loading">
      <div class="workspace">
        <!-- 左侧元数据 -->
        <div class="meta-pane">
          <div class="pane-head">
            <n-icon :component="LayersOutline" :size="15" />
            <span>库结构</span>
            <n-button text size="tiny" style="margin-left:auto" @click="loadMeta">
              <template #icon><n-icon :component="RefreshOutline" /></template>
            </n-button>
          </div>
          <div class="meta-search">
            <n-input v-model:value="metaFilter" size="small" placeholder="搜索表 / 字段" clearable />
          </div>

          <n-spin :show="metaLoading">
            <n-scrollbar style="max-height: calc(100vh - 250px)">
              <div v-if="!filteredTables.length" class="meta-empty">
                暂无元数据<br />
                <span class="meta-empty-hint">请到「数据源」页面点击「刷新元数据」</span>
              </div>

              <div v-for="t in filteredTables" :key="t.name" class="table-block">
                <div class="table-name" @click="toggleTable(t.name)">
                  <n-icon
                    :component="isExpanded(t.name) ? ChevronDownOutline : ChevronForwardOutline"
                    :size="12"
                  />
                  <n-icon :component="DocumentTextOutline" :size="13" />
                  <span class="tbl-label">{{ t.name }}</span>
                  <span class="col-count">{{ t.columns.length }}</span>
                  <n-button text size="tiny" class="insert-btn" @click.stop="insertIdentifierAtCursor(t.name)">
                    插入
                  </n-button>
                </div>
                <template v-if="isExpanded(t.name)">
                  <div
                    v-for="c in t.columns"
                    :key="c.name"
                    class="col-item"
                    @click="insertIdentifierAtCursor(c.name)"
                    :title="`${c.dataType || ''}${c.isPrimaryKey ? ' · 主键' : ''}${c.comment ? ' · ' + c.comment : ''}`"
                  >
                    <div class="col-main">
                      <span class="col-name">{{ c.name }}</span>
                      <span class="col-type">{{ c.dataType }}</span>
                      <n-tag v-if="c.isPrimaryKey" size="tiny" type="warning" :bordered="false">PK</n-tag>
                    </div>
                    <div v-if="c.comment" class="col-comment">{{ c.comment }}</div>
                  </div>
                </template>
              </div>

              <!-- 视图 / 函数 / 存储过程：点击名字插入到 SQL -->
              <div v-if="meta && (meta.views?.length || meta.functions?.length || meta.procedures?.length)" class="obj-section">
                <div v-if="meta.views?.length" class="obj-block">
                  <div class="obj-title" @click="showViews = !showViews">
                    <n-icon :component="showViews ? ChevronDownOutline : ChevronForwardOutline" :size="12" />
                    <span>视图</span>
                    <span class="col-count">{{ meta.views.length }}</span>
                  </div>
                  <div v-if="showViews" class="obj-list">
                    <div v-for="v in meta.views" :key="v" class="obj-item" @click="insertIdentifierAtCursor(v)">
                      {{ v }}
                    </div>
                  </div>
                </div>

                <div v-if="meta.functions?.length" class="obj-block">
                  <div class="obj-title" @click="showFunctions = !showFunctions">
                    <n-icon :component="showFunctions ? ChevronDownOutline : ChevronForwardOutline" :size="12" />
                    <span>函数</span>
                    <span class="col-count">{{ meta.functions.length }}</span>
                  </div>
                  <div v-if="showFunctions" class="obj-list">
                    <div v-for="f in meta.functions" :key="f" class="obj-item" @click="insertAtCursor(f)">
                      {{ f }}
                    </div>
                  </div>
                </div>

                <div v-if="meta.procedures?.length" class="obj-block">
                  <div class="obj-title" @click="showProcedures = !showProcedures">
                    <n-icon :component="showProcedures ? ChevronDownOutline : ChevronForwardOutline" :size="12" />
                    <span>存储过程</span>
                    <span class="col-count">{{ meta.procedures.length }}</span>
                  </div>
                  <div v-if="showProcedures" class="obj-list">
                    <div v-for="p in meta.procedures" :key="p" class="obj-item" @click="insertAtCursor(p)">
                      {{ p }}
                    </div>
                  </div>
                </div>
              </div>
            </n-scrollbar>
          </n-spin>
        </div>

        <!-- 右侧主体 -->
        <div class="main-pane">
          <div class="sql-wrap" :style="{ height: sqlPaneHeight + 'px' }">
            <div class="sql-head">
              <span class="sql-label">SQL 查询</span>
              <n-tag size="tiny" :bordered="false" type="info">仅支持 SELECT / WITH</n-tag>
              <span class="sql-hint">点击左侧表/字段可插入 · 用 @参数名 定义报表参数</span>
              <n-button text size="tiny" style="margin-left:auto" @click="syncParamsFromSql()">
                同步参数
              </n-button>
            </div>
            <SqlEditor
              ref="editorRef"
              v-model="form.sqlContent"
              :height="editorHeight"
              :theme="dark ? 'vs-dark' : 'vs'"
              :schema="editorSchema"
              @update:model-value="() => {}"
            />
          </div>

          <div class="resizer" ref="resizerRef" title="上下拖动调整高度" @mousedown="startResize">
            <span></span>
          </div>

          <div class="bottom-pane" ref="bottomPaneRef" :class="{ dark }"
            :style="{ height: bottomPaneHeight + 'px' }">
            <n-tabs v-model:value="activeTab" type="line" size="small">
              <n-tab-pane name="params" :tab="`参数 (${params.length})`">
                <div class="param-tools">
                  <n-button size="tiny" @click="syncParamsFromSql()">从 SQL 同步</n-button>
                  <span class="param-tip">在 SQL 中写 <code>@参数名</code> 即可，保存时会自动识别并同步</span>
                </div>
                <n-alert v-if="missingInParams.length" type="warning" :bordered="false" style="margin-bottom: 8px">
                  SQL 中还有未同步的参数：
                  <code v-for="m in missingInParams" :key="m" class="mono" style="margin-right:6px">{{ m }}</code>
                  ，点击「从 SQL 同步」即可补齐
                </n-alert>
                <n-data-table
                  :columns="paramColumns"
                  :data="params"
                  :bordered="false"
                  size="small"
                  :single-line="false"
                  :max-height="220"
                  :scroll-x="1500"
                >
                  <template #empty>
                    <div style="padding: 20px; text-align: center; opacity: 0.5; font-size: 13px">
                      SQL 中没有 @参数名，无需配置参数
                    </div>
                  </template>
                </n-data-table>
              </n-tab-pane>

              <n-tab-pane name="preview" :tab="`预览${preview ? ` (${preview.totalCount} 行)` : ''}`">
                <div v-if="!preview" class="pane-empty">点击右上角「预览」查看 SQL 执行结果</div>
                <template v-else>
                  <div class="preview-meta">
                    <n-tag size="small" type="success" :bordered="false">{{ preview.totalCount }} 行</n-tag>
                    <span class="dim">{{ preview.executionTimeMs }} ms</span>
                    <span class="dim">{{ preview.columns.length }} 列</span>
                  </div>
                  <n-data-table
                    :columns="previewColumns"
                    :data="preview.rows"
                    :bordered="false"
                    size="small"
                    :single-line="false"
                    :max-height="200"
                    :scroll-x="preview.columns.length * 140"
                  />
                </template>
              </n-tab-pane>

              <n-tab-pane name="excel" tab="Excel 样式">
                <div class="excel-cfg">
                  <div class="cfg-section-head">
                    <span>导出样式配置</span>
                    <n-button size="tiny" type="primary" :loading="exportPreviewLoading" @click="previewExport">
                      预览导出效果
                    </n-button>
                  </div>
                  <div class="cfg-item">
                    <n-checkbox v-model:checked="sheetCfg.showTitle">显示标题行（合并居中）</n-checkbox>
                  </div>
                  <div class="cfg-item">
                    <n-checkbox v-model:checked="sheetCfg.freezeHeader">冻结表头</n-checkbox>
                  </div>
                  <div class="cfg-item">
                    <n-checkbox v-model:checked="sheetCfg.alternatingRows">斑马纹</n-checkbox>
                  </div>
                  <div class="cfg-item">
                    <n-checkbox v-model:checked="sheetCfg.autoFilter">自动筛选</n-checkbox>
                  </div>
                  <div class="cfg-item">
                    <n-checkbox v-model:checked="sheetCfg.showSummary">合计行（数值列求和）</n-checkbox>
                  </div>
                  <div v-if="sheetCfg.showSummary" class="cfg-item cfg-row summary-cfg">
                    <span class="cfg-label">合计文字</span>
                    <n-input v-model:value="sheetCfg.summaryLabel" size="small" style="width: 96px" placeholder="合计" />
                    <n-checkbox v-model:checked="sheetCfg.summaryBold" size="small">加粗</n-checkbox>
                    <span class="cfg-label">底色</span>
                    <n-color-picker v-model:value="sheetCfg.summaryBackColor" size="small"
                      :show-alpha="false" :modes="['hex']" style="width: 60px" />
                  </div>
                  <div class="cfg-item cfg-row">
                    <n-checkbox v-model:checked="sheetCfg.groupSubtotal">分组小计</n-checkbox>
                    <span class="cfg-label">分组列</span>
                    <n-select v-model:value="sheetCfg.groupBy" size="small" clearable style="width: 160px"
                      placeholder="选择分组字段（导出时自动按该列排序）"
                      :options="columnLabels.filter(c => c.field).map(c => ({ label: c.title || c.field, value: c.field }))" />
                    <span class="cfg-label">小计文字</span>
                    <n-input v-model:value="sheetCfg.groupSubtotalLabel" size="small" style="width: 90px" />
                  </div>
                  <div class="cfg-item">
                    <n-checkbox v-model:checked="sheetCfg.showPageNumber">页脚页码</n-checkbox>
                  </div>
                  <div class="cfg-item cfg-row">
                    <span class="cfg-label">纸张</span>
                    <n-select v-model:value="sheetCfg.paperSize" size="small" style="width: 110px"
                      :options="[{ label: 'A4', value: 'A4' }, { label: 'A3', value: 'A3' }, { label: 'Letter', value: 'Letter' }]" />
                  </div>
                  <div class="cfg-item cfg-row">
                    <span class="cfg-label">方向</span>
                    <n-select v-model:value="sheetCfg.orientation" size="small" style="width: 110px"
                      :options="[{ label: '横向', value: 'Landscape' }, { label: '纵向', value: 'Portrait' }]" />
                    <span class="cfg-label" style="margin-left: 16px">表头底色</span>
                    <n-color-picker v-model:value="sheetCfg.headerColorHex" size="small"
                      :show-alpha="false" :modes="['hex']" style="width: 60px" />
                    <span class="cfg-label" style="margin-left: 16px">标题字号</span>
                    <n-input-number v-model:value="sheetCfg.titleFontSize" size="small" style="width: 80px"
                      :min="10" :max="30" :show-button="false" />
                  </div>

                  <n-divider style="margin: 16px 0 10px" />

                  <div class="cfg-section-head">
                    <span>列设置（列名 / 中文标题 / 合计 / 样式）</span>
                    <div class="cfg-head-actions">
                      <n-button text size="tiny" @click="toggleAllCols">
                        {{ columnLabels.some(c => !c._expanded) ? '全部展开' : '全部收起' }}
                      </n-button>
                      <n-button text size="tiny" type="primary" @click="autoFillLabels">从字段注释自动匹配</n-button>
                    </div>
                  </div>
                  <div class="cfg-tip" style="margin-bottom: 8px">
                    「合计方式」决定该列在合计行里怎么算；不单独设置时，勾选合计行会自动对第一列以外的数值列求和。
                  </div>
                  <div v-for="(c, i) in columnLabels" :key="i" class="col-card">
                    <div class="col-head" @click="c._expanded = !c._expanded">
                      <n-icon size="14" class="col-head-arrow">
                        <ChevronDownOutline v-if="c._expanded" />
                        <ChevronForwardOutline v-else />
                      </n-icon>
                      <span class="col-head-title">{{ c.title || c.field || '未命名列' }}</span>
                      <span v-if="c.title && c.field" class="col-head-field">{{ c.field }}</span>
                      <span class="col-head-meta">
                        <template v-if="c.summary">
                          合计 {{ SUMMARY_OPTIONS.find(o => o.value === c.summary)?.label }}
                        </template>
                        <template v-if="c.align">
                          · {{ ALIGN_OPTIONS.find(o => o.value === c.align)?.label }}
                        </template>
                      </span>
                      <n-button text type="error" size="tiny" @click.stop="columnLabels.splice(i, 1)">
                        <n-icon><TrashOutline /></n-icon>
                      </n-button>
                    </div>

                    <template v-if="c._expanded">
                      <div class="col-line">
                        <n-input v-model:value="c.field" size="small" placeholder="查询列名，如 region" />
                        <n-input v-model:value="c.title" size="small" placeholder="中文标题，如 区域" />
                      </div>
                    <div class="col-line">
                      <n-select v-model:value="c.summary" size="small" style="width: 112px"
                        :options="SUMMARY_OPTIONS" placeholder="合计方式" />
                      <n-select v-model:value="c.align" size="small" style="width: 104px"
                        :options="ALIGN_OPTIONS" placeholder="对齐" />
                      <n-input v-model:value="c.format" size="small" style="width: 150px"
                        placeholder="数字格式：0.00 / yyyy-mm-dd" />
                      <n-input-number v-model:value="c.width" size="small" style="width: 96px"
                        placeholder="列宽" :min="5" :max="80" :show-button="false" />
                    </div>
                    <div class="col-line">
                      <n-checkbox v-model:checked="c.bold" size="small">加粗</n-checkbox>
                      <n-checkbox v-model:checked="c.mergeSame" size="small">相同值合并</n-checkbox>
                      <span class="mini-label">字色</span>
                      <n-color-picker v-model:value="c.fontColor" size="small" :show-alpha="false"
                        :modes="['hex']" style="width: 60px" />
                      <span class="mini-label">底色</span>
                      <n-color-picker v-model:value="c.backColor" size="small" :show-alpha="false"
                        :modes="['hex']" style="width: 60px" />
                      <n-input-number v-model:value="c.fontSize" size="small" style="width: 92px"
                        placeholder="字号" :min="8" :max="24" :show-button="false" />
                    </div>
                    <div class="col-line">
                      <n-select v-model:value="c.conditionOp" size="small" style="width: 132px" clearable
                        :options="CONDITION_OPS" placeholder="条件格式（可选）" />
                      <n-input v-if="c.conditionOp" v-model:value="c.conditionValue" size="small"
                        style="width: 120px" placeholder="比较值" />
                      <n-input v-if="c.conditionOp === 'between'" v-model:value="c.conditionValue2"
                        size="small" style="width: 100px" placeholder="上限" />
                      <template v-if="c.conditionOp">
                        <span class="mini-label">高亮底色</span>
                        <n-color-picker v-model:value="c.conditionBackColor" size="small"
                          :show-alpha="false" :modes="['hex']" style="width: 60px" />
                        <span class="mini-label">字色</span>
                        <n-color-picker v-model:value="c.conditionFontColor" size="small"
                          :show-alpha="false" :modes="['hex']" style="width: 60px" />
                        <n-checkbox v-model:checked="c.conditionBold" size="small">加粗</n-checkbox>
                      </template>
                    </div>
                    </template>
                  </div>
                  <n-button text size="tiny" @click="addLabel">+ 添加列</n-button>

                  <n-divider style="margin: 16px 0 10px" />

                  <div class="cfg-section-head">
                    <span>多 Sheet</span>
                    <n-button text size="tiny" type="primary" @click="addSheet">+ 添加 Sheet</n-button>
                  </div>
                  <div class="cfg-tip">
                    默认导出 1 个 Sheet；勾选某个 Sheet 的「动态拆分」后，会按所选字段的每个值生成一个 Sheet。
                  </div>

                  <!-- 占位符说明：用户看不懂 {xxx} 是什么，这里直接讲清楚 -->
                  <n-alert type="info" :show-icon="true" :bordered="false" class="ph-help">
                    <template #header>关于这些 <code>{xxx}</code> 符号</template>
                    <div class="ph-help-body">
                      标题、副标题、表尾备注里可以用下面这些符号，<b>导出 Excel 时会自动替换成真实值</b>。
                      先点一下某个输入框（标题 / 副标题 / 表尾），再点下面的标签就能插入：
                      <div class="ph-chips">
                        <n-tooltip v-for="p in PLACEHOLDERS" :key="p.token" trigger="hover">
                          <template #trigger>
                            <n-tag
                              class="ph-chip"
                              size="small"
                              type="info"
                              round
                              @click="insertToken(p.token)"
                            >{{ p.token }}</n-tag>
                          </template>
                          <div style="max-width: 260px">
                            <div><b>{{ p.label }}</b></div>
                            <div>{{ p.desc }}</div>
                          </div>
                        </n-tooltip>
                      </div>
                    </div>
                  </n-alert>

                  <div v-for="(s, i) in sheetList" :key="i" class="sheet-card">
                    <div class="sheet-card-head">
                      <span>Sheet {{ i + 1 }}</span>
                      <div class="sheet-card-head-right">
                        <n-checkbox v-model:checked="s.dynamic" size="small">动态拆分</n-checkbox>
                        <n-button text type="error" size="tiny" @click="removeSheet(i)">删除</n-button>
                      </div>
                    </div>

                    <label class="field-label">
                      Sheet 名称（页签名，支持占位符）
                      <span v-if="s.dynamic" class="cfg-hint-inline">可用 {value} 或分组字段名</span>
                    </label>
                    <n-input v-model:value="s.name" size="small" placeholder="如：{school_name}-{param.startDate}" />
                    <div class="ph-preview" v-if="s.name && !s.dynamic">
                      导出后页签名：<b>{{ renderPreview(s.name) }}</b>
                      <span class="ph-note">（Excel 限制 ≤31 字符，超长会自动截断）</span>
                    </div>

                    <div v-if="s.dynamic" class="cfg-row sheet-split-row">
                      <span class="cfg-label">分组字段</span>
                      <n-select
                        v-model:value="s.splitByField"
                        size="small"
                        clearable
                        filterable
                        tag
                        style="width: 220px"
                        :options="columnLabels.filter(c => c.field).map(c => ({ label: `${c.field}${c.title ? '（' + c.title + '）' : ''}`, value: c.field }))"
                        placeholder="选择字段，如 school_name"
                      />
                    </div>

                    <label class="field-label">
                      标题（表格上方的大标题）
                      <span v-if="s.dynamic" class="cfg-hint-inline">可用 {value} 表示分组值</span>
                    </label>
                    <n-input v-model:value="s.title" size="small" placeholder="如：区域销售汇总表"
                      @focus="setFocus(i, 'title')" />
                    <div class="ph-preview" v-if="s.title">导出后显示：<b>{{ renderPreview(s.title) }}</b></div>

                    <label class="field-label">副标题（标题下面一行小字）</label>
                    <n-input v-model:value="s.subTitle" size="small"
                      placeholder="如：统计时间：{param.StartDate} 至 {param.EndDate}"
                      @focus="setFocus(i, 'subTitle')" />
                    <div class="ph-preview" v-if="s.subTitle">导出后显示：<b>{{ renderPreview(s.subTitle) }}</b></div>

                    <div class="field-label-row">
                      <label class="field-label">表尾备注（表格下面，每行一条）</label>
                      <n-select
                        v-model:value="s.footerAlign"
                        size="small"
                        style="width: 92px"
                        :options="[
                          { label: '左对齐', value: 'left' },
                          { label: '居中', value: 'center' },
                          { label: '右对齐', value: 'right' }
                        ]"
                      />
                    </div>
                    <n-input v-model:value="s.footers" type="textarea" :rows="2" size="small"
                      placeholder="如：制表人：{user}" @focus="setFocus(i, 'footers')" />
                    <div class="ph-preview" v-if="s.footers">
                      导出后显示：<br />
                      <b v-for="(line, li) in renderFooters(s.footers)" :key="li">{{ line }}<br /></b>
                    </div>

                    <label class="field-label">数据 SQL（留空则用上面主 SQL；填了就单独查这张表的数据）</label>
                    <n-input v-model:value="s.sql" type="textarea" :rows="2" size="small"
                      placeholder="如：SELECT order_no, region, amount FROM sales_orders WHERE order_date >= @StartDate" />

                    <label class="field-label">元信息 SQL（只返回一行，给 {meta.字段} 取值，如取最大日期）</label>
                    <n-input v-model:value="s.metaSql" type="textarea" :rows="2" size="small"
                      placeholder="如：SELECT MAX(order_date) AS max_date, COUNT(*) AS cnt FROM sales_orders" />
                  </div>
                </div>
              </n-tab-pane>

              <n-tab-pane name="run" tab="运行设置">
                <div class="run-cfg">
                  <div class="run-cfg-grid">
                    <div class="cfg-field">
                      <span class="cfg-field-label">查询超时（秒）</span>
                      <n-input-number v-model:value="runCfg.timeoutSeconds" :min="0" :max="3600"
                        size="small" :show-button="false" />
                      <span class="cfg-field-tip">0 表示不限制；超时会给出可读提示</span>
                    </div>
                    <div class="cfg-field">
                      <span class="cfg-field-label">最大返回行数</span>
                      <n-input-number v-model:value="runCfg.maxRows" :min="0" :max="5000000"
                        size="small" :show-button="false" />
                      <span class="cfg-field-tip">超出后截断并提示，防止一次拉爆内存</span>
                    </div>
                    <div class="cfg-field">
                      <span class="cfg-field-label">结果缓存（秒）</span>
                      <n-input-number v-model:value="runCfg.cacheSeconds" :min="0" :max="86400"
                        size="small" :show-button="false" />
                      <span class="cfg-field-tip">相同参数在有效期内直接命中缓存</span>
                    </div>
                    <div class="cfg-field">
                      <span class="cfg-field-label">分页方式</span>
                      <n-select v-model:value="runCfg.pagingMode" size="small" :options="[
                        { label: '内存分页（默认）', value: 'Client' },
                        { label: '数据库分页（大数据量）', value: 'Server' }
                      ]" />
                      <span class="cfg-field-tip">服务端分页由数据库 LIMIT/OFFSET，适合几十万行</span>
                    </div>
                    <div class="cfg-field">
                      <span class="cfg-field-label">租户内公开</span>
                      <n-switch v-model:value="runCfg.isPublic" />
                      <span class="cfg-field-tip">
                        {{ runCfg.isPublic ? '全部成员可查看并运行' : '私有，仅被授权成员可见' }}
                      </span>
                    </div>
                  </div>
                  <div class="run-cfg-actions">
                    <n-button size="small" @click="clearCache">
                      <template #icon><n-icon :component="TimeOutline" /></template>
                      清空该报表缓存
                    </n-button>
                    <span class="cfg-field-tip">保存模板后设置生效；清空缓存会让下次执行重新查库</span>
                  </div>
                </div>
              </n-tab-pane>

              <n-tab-pane name="chart" tab="图表">
                <div class="chart-cfg">
                  <div class="run-cfg-grid">
                    <div class="cfg-field">
                      <span class="cfg-field-label">图表类型</span>
                      <n-select v-model:value="chartCfg.type" size="small" :options="CHART_TYPES" />
                    </div>
                    <div class="cfg-field">
                      <span class="cfg-field-label">维度（X 轴 / 饼图分类）</span>
                      <n-select v-model:value="chartCfg.dimension" size="small" filterable clearable
                        :options="chartFieldOptions" placeholder="选择维度字段" />
                    </div>
                    <div class="cfg-field">
                      <span class="cfg-field-label">度量（可多选）</span>
                      <n-select v-model:value="chartCfg.measures" size="small" multiple filterable
                        :options="chartFieldOptions" placeholder="选择数值字段" />
                    </div>
                    <div class="cfg-field">
                      <span class="cfg-field-label">图表标题</span>
                      <n-input v-model:value="chartCfg.title" size="small" placeholder="可选" />
                    </div>
                  </div>

                  <div class="chart-switches">
                    <n-checkbox v-model:checked="chartCfg.showLegend">显示图例</n-checkbox>
                    <n-checkbox v-if="chartCfg.type === 'bar'" v-model:checked="chartCfg.horizontal">横向柱状</n-checkbox>
                    <n-checkbox v-if="chartCfg.type === 'bar' || chartCfg.type === 'line' || chartCfg.type === 'area'"
                      v-model:checked="chartCfg.stack">堆叠</n-checkbox>
                    <n-checkbox v-if="chartCfg.type !== 'bar'" v-model:checked="chartCfg.smooth">平滑曲线</n-checkbox>
                  </div>

                  <n-alert type="info" :bordered="false" style="margin: 10px 0">
                    图表在「运行报表」和分享页面按查询结果实时渲染。先在「预览」里查一次数据，这里可以直接看效果。
                  </n-alert>

                  <div v-if="preview && chartCfg.dimension && chartCfg.measures.length" class="chart-preview">
                    <report-chart :config="chartCfg" :rows="preview.rows" :dark="dark" :height="300" />
                  </div>
                  <div v-else class="cfg-tip">
                    请选择维度与度量；若还没预览过数据，点击顶部「预览」后再回到这里。
                  </div>
                </div>
              </n-tab-pane>

              <n-tab-pane name="versions" tab="版本">
                <div class="version-panel">
                  <div class="cfg-section-head">
                    <span>保存历史（可回滚）</span>
                    <n-button size="tiny" :loading="loadingVersions" @click="loadVersions">
                      <template #icon><n-icon :component="GitBranchOutline" /></template>
                      加载版本
                    </n-button>
                  </div>
                  <div v-if="!savedId" class="cfg-tip">新建模板保存后才会生成版本。</div>
                  <div v-else-if="!versions.length" class="cfg-tip">
                    还没有加载版本，点击右上角「加载版本」。
                  </div>
                  <div v-else class="version-list">
                    <div v-for="v in versions" :key="v.id" class="version-item">
                      <div class="version-main">
                        <n-tag size="small" :bordered="false" type="info">v{{ v.version }}</n-tag>
                        <span class="version-summary">{{ v.changeSummary || '保存' }}</span>
                        <span class="dim">{{ v.createdByName || '-' }}</span>
                        <span class="dim">{{ new Date(v.createdAt).toLocaleString('zh-CN') }}</span>
                      </div>
                      <n-button text size="tiny" type="primary" @click="rollbackVersion(v)">回滚</n-button>
                    </div>
                  </div>
                </div>
              </n-tab-pane>

              <n-tab-pane name="info" tab="说明">
                <n-input
                  v-model:value="form.description"
                  type="textarea"
                  :rows="4"
                  placeholder="模板用途说明（可选）"
                />
              </n-tab-pane>
            </n-tabs>
          </div>
        </div>
      </div>
    </n-spin>

    <!-- 参数控件设置 -->
    <n-modal v-model:show="showParamCfg" preset="card" style="width: 560px"
      :title="`参数设置 ${editingParam?.paramName || ''}`">
      <n-alert type="info" :bordered="false" style="margin-bottom: 14px">
        下拉选项可以写固定 JSON：<code>[{"label":"华东","value":"east"}]</code>，
        或写选项 SQL（返回 label / value 两列，支持用其他参数过滤）。
        多选控件会把 <code>@参数</code> 展开成 <code>IN (...)</code> 列表。
      </n-alert>

      <n-form label-placement="top">
        <n-form-item label="显示名称（运行页显示的标签）">
          <n-input v-model:value="paramCfg.displayName" placeholder="如：开始日期" />
        </n-form-item>
        <n-form-item label="控件类型">
          <n-select v-model:value="paramCfg.controlType" :options="CONTROL_TYPES" />
        </n-form-item>
        <n-form-item label="固定选项 JSON">
          <n-input v-model:value="paramCfg.optionsJson" type="textarea" :rows="2"
            placeholder='[{"label":"华东","value":"east"},{"label":"华南","value":"south"}]' />
        </n-form-item>
        <n-form-item label="选项 SQL（优先于固定选项）">
          <n-input v-model:value="paramCfg.optionsSql" type="textarea" :rows="2"
            placeholder="SELECT region_name AS label, region_code AS value FROM dim_region ORDER BY 1" />
        </n-form-item>
        <n-form-item label="参数说明">
          <n-input v-model:value="paramCfg.description" placeholder="可选，显示在参数下方" />
        </n-form-item>
      </n-form>

      <template #footer>
        <div style="display:flex;justify-content:flex-end;gap:10px">
          <n-button @click="showParamCfg = false">取消</n-button>
          <n-button type="primary" @click="applyParamCfg">确定</n-button>
        </div>
      </template>
    </n-modal>

    <!-- AI 生成弹窗 -->
    <n-modal v-model:show="showAi" preset="card" style="width: 720px" :bordered="false" title="AI 生成报表 SQL">
      <n-alert type="info" :bordered="false" style="margin-bottom: 16px">
        使用当前租户已配置的 AI Provider。若尚未配置，请先到「AI 配置」页面添加。
      </n-alert>

      <n-form label-placement="top">
        <n-form-item label="用自然语言描述你需要的报表">
          <n-input
            v-model:value="aiPrompt"
            type="textarea"
            :rows="4"
            placeholder="例如：统计最近 90 天每个销售区域的订单数量和销售总额，按金额倒序，只保留金额大于 10000 的区域"
          />
        </n-form-item>
        <n-form-item label="限定表（可选，可多选）">
          <n-select
            v-model:value="aiTables"
            multiple
            clearable
            filterable
            placeholder="不选则使用全部表；可同时选多张表"
            :options="(meta?.tables || []).map(t => ({ label: t.name, value: t.name }))"
          >
            <template #empty>
              <div class="ai-table-empty">
                {{ form.dataSourceId
                  ? '元数据还没有加载完成，请稍候或先到「数据源」刷新元数据'
                  : '请先在页面上选择数据源' }}
              </div>
            </template>
          </n-select>
        </n-form-item>
      </n-form>

      <n-alert v-if="aiLoading" type="warning" :bordered="false" style="margin-bottom: 12px">
        正在生成：表较多时会先自动挑选相关表，复杂需求可能需要 1–3 分钟，请勿关闭弹窗。
      </n-alert>

      <div v-if="aiResult" class="ai-result">
        <div class="ai-sql-head">
          <span>生成的 SQL</span>
          <n-tag size="tiny" type="success" :bordered="false">{{ aiResult.elapsedMs }} ms</n-tag>
        </div>
        <pre class="ai-sql mono">{{ aiResult.sql }}</pre>
        <div v-if="aiResult.explanation" class="ai-explain">{{ aiResult.explanation }}</div>
        <div v-if="aiResult.parameters?.length" class="ai-params">
          识别参数：
          <code v-for="p in aiResult.parameters" :key="p" class="mono">{{ p }}</code>
        </div>
      </div>

      <template #footer>
        <div style="display:flex;justify-content:flex-end;gap:10px">
          <n-button @click="showAi = false">取消</n-button>
          <n-button type="primary" :loading="aiLoading" @click="doAiGenerate">
            {{ aiResult ? '重新生成' : '开始生成' }}
          </n-button>
          <n-button v-if="aiResult" type="success" @click="applyAiResult">应用到编辑器</n-button>
        </div>
      </template>
    </n-modal>

    <!-- Excel 导出效果预览 -->
    <n-modal
      v-model:show="showExportPreview"
      preset="card"
      title="Excel 导出效果预览"
      :bordered="false"
      style="width: 980px; max-width: 96vw"
    >
      <div class="xl-preview-hint">
        这是按当前配置渲染的效果，导出文件与之结构一致。
        <span class="xl-preview-tip">调整标题、副标题、表尾或列标题后，再次点「预览导出效果」即可刷新。</span>
      </div>

      <n-tabs v-if="exportPreview.length" type="line" size="small" animated>
        <n-tab-pane v-for="(s, idx) in exportPreview" :key="s.name" :name="String(idx)" :tab="s.name">
          <div class="xl-sheet">
            <div v-if="s.title" class="xl-title">{{ s.title }}</div>
            <div v-if="s.subTitle" class="xl-sub">{{ s.subTitle }}</div>
            <table class="xl-table">
              <thead>
                <tr>
                  <th v-for="c in s.columns" :key="c.field">{{ c.label }}</th>
                </tr>
              </thead>
              <tbody>
                <tr v-for="(row, ri) in s.rows" :key="ri">
                  <td v-for="c in s.columns" :key="c.field">{{ fmtCell(row[c.field]) }}</td>
                </tr>
                <tr v-if="s.summaryLabel && s.rows.length" class="xl-summary">
                  <td v-for="(c, ci) in s.columns" :key="c.field">
                    {{ ci === s.summaryLabelColumn ? s.summaryLabel : summaryText(s, c.field) }}
                  </td>
                </tr>
                <tr v-if="!s.rows.length">
                  <td :colspan="Math.max(s.columns.length, 1)" class="xl-empty">没有查询到数据</td>
                </tr>
              </tbody>
            </table>
            <div v-for="(f, fi) in s.footers" :key="fi" class="xl-foot">{{ f }}</div>
            <div v-if="s.totalRows > s.rows.length" class="xl-more">
              共 {{ s.totalRows }} 行，当前预览前 {{ s.rows.length }} 行
            </div>
          </div>
        </n-tab-pane>
      </n-tabs>
      <n-empty v-else description="暂无可预览的 Sheet" />

      <template #footer>
        <div style="display:flex;justify-content:flex-end">
          <n-button @click="showExportPreview = false">关闭</n-button>
        </div>
      </template>
    </n-modal>
  </div>
</template>

<style scoped>
.editor-page {
  display: flex;
  flex-direction: column;
  height: calc(100vh - 58px);
  overflow: hidden;
}

.toolbar {
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: 12px;
  padding: 10px 18px;
  border-bottom: 1px solid rgba(128, 140, 165, 0.16);
  flex-wrap: wrap;
  flex: none;
}

.tb-left {
  display: flex;
  align-items: center;
  gap: 8px;
  flex-wrap: wrap;
}

.tb-right {
  display: flex;
  align-items: center;
  gap: 8px;
}

.name-input {
  width: 200px;
}

.code-input {
  width: 160px;
}

.workspace {
  display: flex;
  flex: 1;
  min-height: 0;
  overflow: hidden;
}

/* 左侧元数据 */
.meta-pane {
  width: 268px;
  flex: none;
  border-right: 1px solid rgba(128, 140, 165, 0.16);
  display: flex;
  flex-direction: column;
  overflow: hidden;
}

.pane-head {
  display: flex;
  align-items: center;
  gap: 7px;
  padding: 11px 14px;
  font-size: 12.5px;
  font-weight: 600;
  border-bottom: 1px solid rgba(128, 140, 165, 0.1);
}

.meta-search {
  padding: 9px 12px;
}

.meta-empty {
  padding: 30px 16px;
  text-align: center;
  font-size: 12.5px;
  opacity: 0.5;
  line-height: 1.9;
}

.meta-empty-hint {
  font-size: 11.5px;
  opacity: 0.7;
}

.table-block {
  margin-bottom: 6px;
}

.table-name {
  display: flex;
  align-items: center;
  gap: 6px;
  padding: 6px 14px;
  font-size: 12.5px;
  font-weight: 600;
  cursor: pointer;
  border-radius: 6px;
  transition: background 0.15s;
}

.table-name:hover {
  background: rgba(47, 92, 255, 0.09);
  color: #2f5cff;
}

.col-count {
  margin-left: auto;
  font-size: 10.5px;
  opacity: 0.4;
  font-weight: 500;
}

.tbl-label {
  flex: 1;
  overflow: hidden;
  text-overflow: ellipsis;
  white-space: nowrap;
}

.insert-btn {
  opacity: 0;
  font-size: 11px;
  transition: opacity 0.15s;
}

.table-name:hover .insert-btn {
  opacity: 0.75;
}

.obj-section {
  margin-top: 10px;
  border-top: 1px dashed rgba(128, 140, 165, 0.2);
  padding-top: 6px;
}

.obj-title {
  display: flex;
  align-items: center;
  gap: 6px;
  padding: 6px 14px;
  font-size: 12px;
  font-weight: 600;
  cursor: pointer;
  border-radius: 6px;
  opacity: 0.85;
}

.obj-title:hover {
  background: rgba(128, 140, 165, 0.1);
}

.obj-list {
  padding: 2px 0 4px;
}

.obj-item {
  padding: 4px 14px 4px 32px;
  font-size: 12px;
  font-family: 'JetBrains Mono', Consolas, monospace;
  cursor: pointer;
  border-radius: 5px;
  overflow: hidden;
  text-overflow: ellipsis;
  white-space: nowrap;
}

.obj-item:hover {
  background: rgba(47, 92, 255, 0.09);
  color: #2f5cff;
}

.param-tools {
  display: flex;
  align-items: center;
  gap: 10px;
  margin-bottom: 8px;
}

.param-tip {
  font-size: 11.5px;
  opacity: 0.55;
}

.col-item {
  display: flex;
  flex-direction: column;
  align-items: stretch;
  gap: 1px;
  padding: 4px 14px 4px 30px;
  font-size: 12px;
  cursor: pointer;
  border-radius: 5px;
  transition: background 0.14s;
}

.col-main {
  display: flex;
  align-items: center;
  gap: 6px;
}

.col-comment {
  font-size: 10.5px;
  opacity: 0.42;
  padding-left: 1px;
  overflow: hidden;
  text-overflow: ellipsis;
  white-space: nowrap;
}

.col-item:hover {
  background: rgba(128, 140, 165, 0.1);
}

.col-name {
  flex: 1;
  overflow: hidden;
  text-overflow: ellipsis;
  white-space: nowrap;
}

.col-type {
  font-size: 10.5px;
  opacity: 0.38;
  max-width: 82px;
  overflow: hidden;
  text-overflow: ellipsis;
  white-space: nowrap;
}

/* 右侧主体 */
.main-pane {
  flex: 1;
  display: flex;
  flex-direction: column;
  min-width: 0;
  padding: 12px 16px 0;
  overflow: hidden;
}

.sql-wrap {
  flex: none;
  display: flex;
  flex-direction: column;
  min-height: 0;
}

/* 上下分栏拖拽条 */
.resizer {
  flex: none;
  height: 12px;
  margin: 2px 0 0;
  display: flex;
  align-items: center;
  justify-content: center;
  cursor: row-resize;
  user-select: none;
}

.resizer span {
  width: 46px;
  height: 3px;
  border-radius: 2px;
  background: rgba(128, 140, 165, 0.35);
  transition: background 0.2s, width 0.2s;
}

.resizer:hover span {
  width: 72px;
  background: #2f5cff;
}

.sql-head {
  display: flex;
  align-items: center;
  gap: 9px;
  margin-bottom: 8px;
}

.sql-label {
  font-size: 12.5px;
  font-weight: 650;
}

.sql-hint {
  font-size: 11.5px;
  opacity: 0.42;
}

.bottom-pane {
  flex: none;
  min-height: 0;
  overflow-y: auto;
  overflow-x: hidden;
  margin-top: 0;
}

/* 标签栏吸顶，下面内容整体滚动 */
.bottom-pane :deep(.n-tabs-nav) {
  position: sticky;
  top: 0;
  z-index: 6;
  background: #fff;
}

.bottom-pane.dark :deep(.n-tabs-nav) {
  background: #18181c;
}

.bottom-pane :deep(.n-tab-pane) {
  max-height: none;
  overflow: visible;
}

.pane-empty {
  padding: 26px;
  text-align: center;
  font-size: 12.5px;
  opacity: 0.42;
}

.preview-meta {
  display: flex;
  align-items: center;
  gap: 12px;
  margin-bottom: 9px;
}

.dim {
  font-size: 11.5px;
  opacity: 0.45;
}

.excel-cfg {
  display: grid;
  grid-template-columns: repeat(auto-fit, minmax(230px, 1fr));
  gap: 12px 24px;
  padding: 6px 2px;
}

.cfg-section-head {
  grid-column: 1 / -1;
  display: flex;
  align-items: center;
  justify-content: space-between;
  font-size: 12px;
  font-weight: 600;
  opacity: 0.8;
  margin-bottom: 8px;
}

.cfg-head-actions {
  display: flex;
  align-items: center;
  gap: 12px;
}

.col-head {
  display: flex;
  align-items: center;
  gap: 8px;
  padding: 2px 0;
  cursor: pointer;
  user-select: none;
}

.col-head-arrow {
  opacity: 0.5;
  flex-shrink: 0;
}

.col-head-title {
  font-size: 13px;
  font-weight: 600;
}

.col-head-field {
  font-size: 12px;
  opacity: 0.5;
}

.col-head-meta {
  margin-left: auto;
  font-size: 12px;
  opacity: 0.6;
  white-space: nowrap;
}

.col-card {
  grid-column: 1 / -1;
  padding: 8px 10px;
  margin-bottom: 8px;
  border-radius: 6px;
  background: rgba(128, 140, 165, 0.06);
  border: 1px solid rgba(128, 140, 165, 0.12);
}

.col-line {
  display: flex;
  align-items: center;
  gap: 8px;
  margin-top: 6px;
  flex-wrap: wrap;
  row-gap: 6px;
}

.col-line:first-child {
  margin-top: 0;
}

.mini-label {
  font-size: 11.5px;
  opacity: 0.65;
  white-space: nowrap;
}

.summary-cfg {
  gap: 8px;
  flex-wrap: wrap;
}

.cfg-tip {
  grid-column: 1 / -1;
  font-size: 11.5px;
  opacity: 0.5;
  line-height: 1.6;
}

.sheet-card {
  grid-column: 1 / -1;
  padding: 12px 14px;
  border-radius: 8px;
  background: rgba(128, 140, 165, 0.06);
  border: 1px solid rgba(128, 140, 165, 0.14);
}

.field-label {
  display: block;
  margin: 8px 0 4px;
  font-size: 11.5px;
  font-weight: 600;
  opacity: 0.75;
}

.field-label:first-child {
  margin-top: 0;
}

.ph-preview {
  margin: 4px 0 2px;
  padding: 4px 8px;
  font-size: 11.5px;
  line-height: 1.7;
  color: #18a058;
  background: rgba(24, 160, 88, 0.08);
  border-radius: 4px;
  word-break: break-all;
}

.ph-note {
  margin-left: 6px;
  color: #999;
}

.ph-help {
  grid-column: 1 / -1;
  margin-bottom: 12px;
}

.ph-help-body {
  font-size: 12px;
  line-height: 1.7;
}

.ph-chips {
  display: flex;
  flex-wrap: wrap;
  gap: 6px;
  margin-top: 8px;
}

.ph-chip {
  cursor: pointer;
  font-family: ui-monospace, Consolas, monospace;
}

.sheet-card-head {
  display: flex;
  align-items: center;
  justify-content: space-between;
  font-size: 12px;
  font-weight: 600;
  margin-bottom: 8px;
  opacity: 0.8;
}

.field-label-row {
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: 10px;
}

.sheet-card-head-right {
  display: flex;
  align-items: center;
  gap: 12px;
}

.sheet-split-row {
  margin-top: 10px;
}

.cfg-hint {
  font-size: 12px;
  opacity: 0.6;
}

.cfg-hint-inline {
  margin-left: 6px;
  font-size: 12px;
  font-weight: normal;
  opacity: 0.6;
}

.cfg-row {
  display: flex;
  align-items: center;
  gap: 10px;
  /* 多控件的一行占满整行宽度，空间不够时换行，避免把复选框文字挤成竖排 */
  flex-wrap: wrap;
  grid-column: 1 / -1;
}

/* 复选框文字不允许逐字换行 */
:deep(.n-checkbox__label) {
  white-space: nowrap;
}

.cfg-label {
  font-size: 12.5px;
  opacity: 0.7;
  min-width: 42px;
  white-space: nowrap;
}

/* AI */
.ai-table-empty {
  padding: 8px 12px;
  font-size: 12.5px;
  opacity: 0.7;
}

.ai-result {
  margin-top: 14px;
  border: 1px solid rgba(47, 92, 255, 0.22);
  border-radius: 10px;
  overflow: hidden;
}

.ai-sql-head {
  display: flex;
  align-items: center;
  justify-content: space-between;
  padding: 8px 12px;
  background: rgba(47, 92, 255, 0.07);
  font-size: 12px;
  font-weight: 600;
}

.ai-sql {
  margin: 0;
  padding: 12px 14px;
  max-height: 220px;
  overflow: auto;
  background: rgba(128, 140, 165, 0.06);
  white-space: pre-wrap;
  line-height: 1.65;
}

.ai-explain {
  padding: 9px 14px;
  font-size: 12.5px;
  opacity: 0.72;
  border-top: 1px solid rgba(128, 140, 165, 0.12);
}

.ai-params {
  padding: 9px 14px;
  font-size: 12px;
  border-top: 1px solid rgba(128, 140, 165, 0.12);
  display: flex;
  gap: 7px;
  flex-wrap: wrap;
  align-items: center;
}

.ai-params code {
  background: rgba(194, 37, 92, 0.1);
  color: #c2255c;
  padding: 1px 7px;
  border-radius: 4px;
}
.xl-preview-hint {
  font-size: 12px;
  opacity: 0.65;
  margin-bottom: 10px;
  line-height: 1.7;
}

.xl-preview-tip {
  opacity: 0.8;
}

/* 模拟 Excel 纸张 */
.xl-sheet {
  max-height: 60vh;
  padding: 18px 20px;
  overflow: auto;
  color: #1f2430;
  background: #fff;
  border: 1px solid #e3e7ef;
  border-radius: 6px;
}

.xl-title {
  padding: 6px 0 10px;
  font-size: 20px;
  font-weight: 700;
  text-align: center;
}

.xl-sub {
  padding-bottom: 8px;
  font-size: 11.5px;
  color: #8a93a6;
  text-align: right;
}

.xl-table {
  width: 100%;
  font-size: 12px;
  border-collapse: collapse;
}

.xl-table th {
  padding: 7px 10px;
  font-weight: 600;
  color: #fff;
  white-space: nowrap;
  background: #2f5cff;
  border: 1px solid #d7dce6;
}

.xl-table td {
  padding: 6px 10px;
  white-space: nowrap;
  border: 1px solid #e1e5ee;
}

.xl-table tbody tr:nth-child(even) td {
  background: #f7f9fc;
}

.xl-table tbody tr.xl-summary td {
  font-weight: 600;
  background: #f0f3f8;
  border-top: 2px solid #d7dce6;
}

.xl-empty {
  padding: 18px 0 !important;
  color: #98a0b3;
  text-align: center;
}

.xl-foot {
  margin-top: 10px;
  font-size: 12px;
  color: #3a4255;
}

.xl-more {
  margin-top: 8px;
  font-size: 11.5px;
  color: #98a0b3;
}

/* 运行设置 / 图表 / 版本 */
.run-cfg,
.chart-cfg,
.version-panel {
  padding: 4px 2px;
  overflow: auto;
  max-height: 100%;
}

.run-cfg-grid {
  display: grid;
  grid-template-columns: repeat(auto-fill, minmax(220px, 1fr));
  gap: 14px;
}

.cfg-field {
  display: flex;
  flex-direction: column;
  gap: 5px;
}

.cfg-field-label {
  font-size: 12px;
  font-weight: 600;
}

.cfg-field-tip {
  font-size: 11px;
  opacity: 0.45;
  line-height: 1.5;
}

.run-cfg-actions {
  display: flex;
  align-items: center;
  gap: 12px;
  margin-top: 16px;
  padding-top: 12px;
  border-top: 1px dashed rgba(128, 140, 165, 0.2);
}

.chart-switches {
  display: flex;
  align-items: center;
  gap: 16px;
  margin-top: 14px;
  flex-wrap: wrap;
}

.chart-preview {
  border: 1px solid rgba(128, 140, 165, 0.16);
  border-radius: 10px;
  padding: 8px 8px 2px;
}

.version-list {
  display: flex;
  flex-direction: column;
  gap: 6px;
  max-height: 260px;
  overflow: auto;
}

.version-item {
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: 12px;
  padding: 8px 10px;
  border: 1px solid rgba(128, 140, 165, 0.14);
  border-radius: 8px;
}

.version-main {
  display: flex;
  align-items: center;
  gap: 10px;
  font-size: 12.5px;
  flex-wrap: wrap;
}

.version-summary {
  font-weight: 600;
}

.dim {
  font-size: 11px;
  opacity: 0.45;
}
</style>
