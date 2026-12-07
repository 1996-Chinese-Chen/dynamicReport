<script setup lang="ts">
import { ref, computed, onMounted, watch, h } from 'vue'
import { useRoute, useRouter } from 'vue-router'
import {
  NButton, NIcon, NSelect, NInput, NSwitch, NDataTable, NTag, NEmpty,
  NSpin, useMessage, NDatePicker, NTooltip, NInputNumber, NModal,
  NCheckbox, NAlert, NDivider
} from 'naive-ui'
import type { DataTableColumns } from 'naive-ui'
import {
  PlayCircleOutline, DownloadOutline, RefreshOutline, TimeOutline,
  ShareSocialOutline, BarChartOutline, CopyOutline, ChevronDownOutline,
  ChevronForwardOutline
} from '@vicons/ionicons5'
import {
  api, type PagedResponse, type TemplateDetail, type TemplateItem,
  type ReportResult, type ParameterOption
} from '@/api'
import ReportChart, { type ChartConfig } from '@/components/ReportChart.vue'
import { useAuthStore } from '@/stores/auth'

const route = useRoute()
const router = useRouter()
const message = useMessage()
const auth = useAuthStore()

const loadingTpls = ref(false)
const tplOptions = ref<{ label: string; value: number }[]>([])
const selectedId = ref<number | null>(null)
const detail = ref<TemplateDetail | null>(null)
const loadingDetail = ref(false)

const paramValues = ref<Record<string, any>>({})
const optionsMap = ref<Record<string, ParameterOption[]>>({})
const running = ref(false)
const result = ref<ReportResult | null>(null)
const pageIndex = ref(1)
const pageSize = ref(20)

const downloading = ref<string | null>(null)
const lastRunAt = ref<string>('')
const elapsed = ref(0)
const showParams = ref(true)

const parsedChart = computed<ChartConfig | null>(() => {
  const raw = detail.value?.chartConfig
  if (!raw) return null
  try {
    const cfg = JSON.parse(raw)
    if (!cfg?.dimension || !cfg?.measures?.length) return null
    return cfg
  } catch { return null }
})

async function loadTemplates() {
  loadingTpls.value = true
  try {
    const r = await api.get<PagedResponse<TemplateItem>>('/templates', { pageIndex: 1, pageSize: 300 })
    tplOptions.value = r.items.filter((t) => t.isActive).map((t) => ({
      label: `${t.name}　(${t.code})`,
      value: t.id
    }))
    const fromRoute = Number(route.params.id)
    if (fromRoute) selectedId.value = fromRoute
    else if (tplOptions.value.length) selectedId.value = tplOptions.value[0].value
  } catch (e: any) {
    message.error(e.message)
  } finally {
    loadingTpls.value = false
  }
}

async function loadDetail() {
  if (!selectedId.value) {
    detail.value = null
    return
  }
  loadingDetail.value = true
  result.value = null
  optionsMap.value = {}
  try {
    const d = await api.get<TemplateDetail>(`/templates/${selectedId.value}`)
    detail.value = d
    const vals: Record<string, any> = {}
    for (const p of d.parameters) {
      const ctrl = p.controlType || 'input'
      if (ctrl === 'multi') {
        vals[p.paramName] = p.defaultValue
          ? String(p.defaultValue).split(',').map((s) => s.trim()).filter(Boolean)
          : []
      } else if (p.paramType === 5 || p.paramType === 4) {
        vals[p.paramName] = p.defaultValue ? new Date(p.defaultValue).getTime() : null
      } else if (p.paramType === 6) {
        vals[p.paramName] = p.defaultValue === 'true' || p.defaultValue === '1'
      } else {
        vals[p.paramName] = p.defaultValue ?? ''
      }
    }
    paramValues.value = vals
    await loadOptions()
  } catch (e: any) {
    message.error(e.message)
  } finally {
    loadingDetail.value = false
  }
}

/** 加载下拉 / 多选参数的可选项（固定 JSON 或选项 SQL） */
async function loadOptions() {
  if (!detail.value) return
  for (const p of detail.value.parameters) {
    const ctrl = p.controlType || 'input'
    if (ctrl !== 'select' && ctrl !== 'multi') continue
    try {
      const params: Record<string, any> = {}
      for (const q of detail.value.parameters) {
        if (q.paramName === p.paramName) continue
        const v = paramValues.value[q.paramName]
        if (v !== null && v !== undefined && v !== '') params[q.paramName] = v
      }
      optionsMap.value[p.paramName] = await api.post<ParameterOption[]>(
        `/templates/${detail.value.id}/parameter-options`,
        { paramName: p.paramName.replace(/^@/, ''), parameters: params }
      )
    } catch {
      optionsMap.value[p.paramName] = []
    }
  }
}

onMounted(loadTemplates)
watch(selectedId, loadDetail)
watch(() => route.params.id, (v) => {
  if (v) selectedId.value = Number(v)
})

function fmtParam(v: any, type: number) {
  if (v === null || v === undefined || v === '') return null
  if (type === 4) return new Date(v).toISOString().replace('T', ' ').slice(0, 19)
  if (type === 5) {
    const d = new Date(v)
    return `${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, '0')}-${String(d.getDate()).padStart(2, '0')}`
  }
  return v
}

function buildPayload() {
  const payload: Record<string, any> = {}
  for (const p of detail.value?.parameters || []) {
    if (p.sourceType !== 0) continue
    const ctrl = p.controlType || 'input'
    const raw = paramValues.value[p.paramName]
    if (ctrl === 'multi') {
      if (Array.isArray(raw) && raw.length) payload[p.paramName] = raw
      else if (p.isRequired && !p.defaultValue) {
        message.warning(`请选择 ${p.displayName || p.paramName}`)
        return null
      }
      continue
    }
    const v = fmtParam(raw, p.paramType)
    if (v !== null && v !== '') payload[p.paramName] = v
    else if (p.isRequired && !p.defaultValue) {
      message.warning(`请填写 ${p.displayName || p.paramName}`)
      return null
    }
  }
  return payload
}

async function run(resetPage = true) {
  if (!selectedId.value) return message.warning('请选择模板')
  if (resetPage) pageIndex.value = 1

  const payload = buildPayload()
  if (payload === null) return

  running.value = true
  const t0 = performance.now()
  try {
    const r = await api.post<ReportResult>('/reports/execute', {
      templateId: selectedId.value,
      parameters: payload,
      pageSize: pageSize.value,
      pageIndex: pageIndex.value,
      outputFormat: 'Json'
    })
    result.value = r
    elapsed.value = Math.round(performance.now() - t0)
    lastRunAt.value = new Date().toLocaleTimeString('zh-CN', { hour12: false })
    if (r.truncated) {
      message.warning(`结果超过模板行数上限，已截断为 ${r.totalCount} 行`)
    } else {
      message.success(`执行成功：${r.totalCount} 行 / ${r.executionTimeMs}ms${r.cacheHit ? '（缓存命中）' : ''}`)
    }
  } catch (e: any) {
    message.error(e.message)
  } finally {
    running.value = false
  }
}

async function exportAs(format: 'Excel' | 'Csv') {
  if (!selectedId.value) return
  const payload = buildPayload()
  if (payload === null) return
  downloading.value = format
  try {
    const r = await api.post<ReportResult>('/reports/execute', {
      templateId: selectedId.value,
      parameters: payload,
      pageSize: 0,
      pageIndex: 1,
      outputFormat: format
    })
    if (r.downloadUrl) {
      const fileName = r.downloadUrl.split('/').pop() || 'report.xlsx'
      const resp = await fetch(`/api/reports/download/${encodeURIComponent(fileName)}`, {
        headers: { Authorization: `Bearer ${localStorage.getItem('dr_token') || ''}` }
      })
      if (!resp.ok) {
        message.error('下载失败：文件不存在或已过期被清理')
        return
      }
      const blob = await resp.blob()
      const a = document.createElement('a')
      a.href = URL.createObjectURL(blob)
      a.download = fileName
      a.click()
      URL.revokeObjectURL(a.href)
      message.success(`${format} 已生成，开始下载`)
    } else {
      message.warning('未返回下载地址')
    }
  } catch (e: any) {
    message.error(e.message)
  } finally {
    downloading.value = null
  }
}

// ===== 分享 =====
const showShare = ref(false)
const sharing = ref(false)
const shareForm = ref({ expiresHours: 168, password: '', maxViews: 0, allowExport: true })
const shareLink = ref('')

async function createShare() {
  if (!selectedId.value) return
  const payload = buildPayload()
  if (payload === null) return
  sharing.value = true
  try {
    const r = await api.post<{ token: string; path: string; expiresAt?: string }>('/reports/share', {
      templateId: selectedId.value,
      parameters: payload,
      expiresHours: shareForm.value.expiresHours,
      password: shareForm.value.password || null,
      maxViews: shareForm.value.maxViews,
      allowExport: shareForm.value.allowExport,
      name: detail.value?.name
    })
    const base = `${location.origin}${location.pathname}#`
    shareLink.value = `${base}/share/${r.token}`
    message.success('分享链接已生成')
  } catch (e: any) {
    message.error(e.message)
  } finally {
    sharing.value = false
  }
}

async function copyShare() {
  try {
    await navigator.clipboard.writeText(shareLink.value)
    message.success('链接已复制')
  } catch {
    message.warning('复制失败，请手动选择复制')
  }
}

const columnTitleMap = computed<Record<string, string>>(() => {
  const map: Record<string, string> = {}
  try {
    const cfg = JSON.parse(detail.value?.sheetConfigs || '{}')
    const cols = cfg?.sheets?.[0]?.columns || []
    for (const c of cols) if (c?.field) map[String(c.field)] = c.title || String(c.field)
  } catch {
    /* 配置缺失时回退英文列名 */
  }
  return map
})

const resultColumns = computed<DataTableColumns<any>>(() => {
  if (!result.value) return []
  return result.value.columns.map((c) => ({
    title: columnTitleMap.value[c] || c,
    key: c,
    minWidth: 130,
    ellipsis: { tooltip: true },
    sorter: (a: any, b: any) => {
      const x = a[c], y = b[c]
      if (x === y) return 0
      if (x === null || x === undefined) return 1
      if (y === null || y === undefined) return -1
      if (typeof x === 'number' && typeof y === 'number') return x - y
      return String(x).localeCompare(String(y))
    },
    render: (row: any) => {
      const v = row[c]
      if (v === null || v === undefined) return h('span', { style: 'opacity:.28' }, 'NULL')
      if (typeof v === 'number') return h('span', { style: 'font-variant-numeric:tabular-nums' }, v.toLocaleString())
      return String(v)
    }
  }))
})

const visibleParams = computed(() =>
  (detail.value?.parameters || []).filter((p) => p.sourceType === 0)
)
</script>

<template>
  <div class="page-container">
    <div class="page-header">
      <div>
        <h2 class="page-title">运行报表</h2>
        <div class="page-subtitle">填写参数后执行，支持表格、图表与 Excel / CSV 导出</div>
      </div>
      <div class="flex-row">
        <n-tooltip v-if="lastRunAt" trigger="hover">
          <template #trigger>
            <n-tag size="small" :bordered="false" type="success">
              <template #icon><n-icon :component="TimeOutline" /></template>
              {{ lastRunAt }} · {{ elapsed }}ms
            </n-tag>
          </template>
          上次执行时间
        </n-tooltip>
        <n-button :loading="loadingDetail" @click="loadDetail">
          <template #icon><n-icon :component="RefreshOutline" /></template>
          刷新
        </n-button>
      </div>
    </div>

    <div class="run-card">
      <div class="selector-row">
        <n-select
          v-model:value="selectedId"
          :options="tplOptions"
          :loading="loadingTpls"
          filterable
          placeholder="选择要运行的报表模板"
          style="flex: 1; min-width: 240px"
        />
        <n-button type="primary" :loading="running" @click="run()">
          <template #icon><n-icon :component="PlayCircleOutline" /></template>
          执行
        </n-button>
        <n-button :loading="downloading === 'Excel'" @click="exportAs('Excel')">
          <template #icon><n-icon :component="DownloadOutline" /></template>
          Excel
        </n-button>
        <n-button :loading="downloading === 'Csv'" @click="exportAs('Csv')">
          <template #icon><n-icon :component="DownloadOutline" /></template>
          CSV
        </n-button>
        <n-button @click="showShare = true; shareLink = ''">
          <template #icon><n-icon :component="ShareSocialOutline" /></template>
          分享
        </n-button>
      </div>

      <n-spin :show="loadingDetail">
        <div v-if="detail" class="param-head" @click="showParams = !showParams">
          <n-icon :component="showParams ? ChevronDownOutline : ChevronForwardOutline" :size="14" />
          <span>查询条件</span>
          <n-tag size="tiny" :bordered="false">{{ visibleParams.length }}</n-tag>
        </div>
        <div v-if="detail && showParams" class="param-row">
          <div v-for="p in visibleParams" :key="p.paramName" class="param-field">
            <label class="param-label">
              <span class="param-title">{{ p.displayName || p.paramName }}</span>
              <code v-if="p.displayName" class="mono">{{ p.paramName }}</code>
              <span v-if="p.description" class="param-desc">{{ p.description }}</span>
            </label>

            <n-select
              v-if="(p.controlType || 'input') === 'multi'"
              v-model:value="paramValues[p.paramName]"
              :options="(optionsMap[p.paramName] || []) as any"
              multiple
              filterable
              clearable
              placeholder="可多选（用于 IN 查询）"
            />
            <n-select
              v-else-if="(p.controlType || 'input') === 'select'"
              v-model:value="paramValues[p.paramName]"
              :options="(optionsMap[p.paramName] || []) as any"
              filterable
              clearable
              :placeholder="p.defaultValue || '请选择'"
            />
            <n-date-picker
              v-else-if="p.paramType === 5"
              v-model:value="paramValues[p.paramName]"
              type="date"
              clearable
              style="width: 100%"
            />
            <n-date-picker
              v-else-if="p.paramType === 4"
              v-model:value="paramValues[p.paramName]"
              type="datetime"
              clearable
              style="width: 100%"
            />
            <n-switch
              v-else-if="p.paramType === 6"
              v-model:value="paramValues[p.paramName]"
            />
            <n-input-number
              v-else-if="p.paramType === 1 || p.paramType === 2 || p.paramType === 3"
              v-model:value="paramValues[p.paramName]"
              :show-button="false"
              clearable
              style="width: 100%"
              :placeholder="p.defaultValue || '请输入数字'"
            />
            <n-input
              v-else
              v-model:value="paramValues[p.paramName]"
              :placeholder="p.defaultValue || '请输入'"
              clearable
              @keyup.enter="run()"
            />
          </div>

          <div v-if="!visibleParams.length" class="no-param">
            该模板无需参数，直接点击「执行」
          </div>
        </div>
      </n-spin>
    </div>

    <div v-if="result" class="result-wrap">
      <div class="result-head">
        <div class="flex-row" style="flex-wrap: wrap">
          <n-tag type="success" :bordered="false" size="small">{{ result.totalCount }} 行</n-tag>
          <n-tag :bordered="false" size="small" type="info">{{ result.columns.length }} 列</n-tag>
          <n-tag v-if="result.cacheHit" :bordered="false" size="small" type="warning">缓存命中</n-tag>
          <n-tag v-if="result.truncated" :bordered="false" size="small" type="error">已按行数上限截断</n-tag>
          <span class="dim">耗时 {{ result.executionTimeMs }}ms</span>
        </div>
        <div class="flex-row">
          <n-select
            v-model:value="pageSize"
            size="small"
            style="width: 110px"
            :options="[{ label: '20 条/页', value: 20 }, { label: '50 条/页', value: 50 }, { label: '100 条/页', value: 100 }, { label: '200 条/页', value: 200 }, { label: '全部', value: 0 }]"
            @update:value="run(true)"
          />
        </div>
      </div>

      <div v-if="parsedChart" class="chart-card">
        <div class="chart-head">
          <n-icon :component="BarChartOutline" :size="15" />
          <span>图表预览</span>
          <span class="dim">维度：{{ parsedChart.dimension }}　度量：{{ parsedChart.measures.join('、') }}</span>
        </div>
        <report-chart :config="parsedChart" :rows="result.rows" :dark="auth.dark" :height="340" />
      </div>

      <n-data-table
        :columns="resultColumns"
        :data="result.rows"
        remote
        :bordered="false"
        size="small"
        :single-line="false"
        :max-height="520"
        :scroll-x="result.columns.length * 140"
        :pagination="pageSize > 0 && result.totalCount > pageSize ? {
          page: pageIndex,
          pageSize,
          itemCount: result.totalCount,
          onChange: (p: number) => { pageIndex = p; run(false) }
        } : false"
        style="border-radius: 10px; overflow: hidden"
      />
    </div>

    <div v-else class="result-wrap result-empty">
      <n-empty description="执行后在这里查看表格与图表" style="padding: 60px 0" />
    </div>

    <!-- 分享链接 -->
    <n-modal v-model:show="showShare" preset="card" title="分享报表" style="width: 520px">
      <n-alert type="info" :bordered="false" style="margin-bottom: 14px">
        分享链接会把当前填写的参数一起保存，打开链接即可查看同一份数据；可设置有效期与访问密码。
      </n-alert>
      <div class="share-form">
        <div class="share-row">
          <span>有效期</span>
          <n-select
            v-model:value="shareForm.expiresHours"
            :options="[
              { label: '1 小时', value: 1 },
              { label: '24 小时', value: 24 },
              { label: '7 天', value: 168 },
              { label: '30 天', value: 720 },
              { label: '永久', value: 0 }
            ]"
            style="width: 130px"
          />
        </div>
        <div class="share-row">
          <span>访问密码</span>
          <n-input v-model:value="shareForm.password" placeholder="留空则无需密码" style="width: 220px" />
        </div>
        <div class="share-row">
          <span>最多访问</span>
          <n-input-number v-model:value="shareForm.maxViews" :min="0" style="width: 130px"
            placeholder="0 表示不限" />
        </div>
        <div class="share-row">
          <span>允许导出</span>
          <n-checkbox v-model:checked="shareForm.allowExport">允许对方下载 Excel / CSV</n-checkbox>
        </div>
      </div>

      <div v-if="shareLink" class="share-result">
        <n-input :value="shareLink" readonly />
        <n-button type="primary" @click="copyShare">
          <template #icon><n-icon :component="CopyOutline" /></template>
          复制
        </n-button>
      </div>

      <template #footer>
        <div class="flex-row" style="justify-content: flex-end">
          <n-button @click="showShare = false">关闭</n-button>
          <n-button type="primary" :loading="sharing" @click="createShare">生成链接</n-button>
        </div>
      </template>
    </n-modal>
  </div>
</template>

<style scoped>
.run-card {
  background: rgba(128, 140, 165, 0.055);
  border: 1px solid rgba(128, 140, 165, 0.14);
  border-radius: 12px;
  padding: 16px 18px;
  margin-bottom: 16px;
}

.selector-row {
  display: flex;
  gap: 10px;
  align-items: center;
  flex-wrap: wrap;
}

.param-head {
  display: flex;
  align-items: center;
  gap: 6px;
  margin-top: 14px;
  font-size: 12.5px;
  font-weight: 600;
  cursor: pointer;
  user-select: none;
}

.param-row {
  display: grid;
  grid-template-columns: repeat(auto-fill, minmax(210px, 1fr));
  gap: 14px;
  margin-top: 12px;
}

.param-field {
  display: flex;
  flex-direction: column;
  gap: 5px;
}

.param-label {
  display: flex;
  align-items: baseline;
  gap: 7px;
  font-size: 12.5px;
}

.param-title {
  font-weight: 600;
}

.param-label code {
  color: #c2255c;
  font-size: 11px;
  opacity: 0.75;
}

.param-desc {
  font-size: 11px;
  opacity: 0.45;
}

.no-param {
  grid-column: 1 / -1;
  font-size: 12.5px;
  opacity: 0.45;
  padding: 4px 0;
}

.result-wrap {
  background: rgba(128, 140, 165, 0.04);
  border: 1px solid rgba(128, 140, 165, 0.14);
  border-radius: 12px;
  padding: 14px 16px 16px;
  min-height: 200px;
}

.result-empty {
  display: flex;
  align-items: center;
  justify-content: center;
  min-height: 180px;
}

.result-head {
  display: flex;
  align-items: center;
  justify-content: space-between;
  margin-bottom: 12px;
}

.chart-card {
  border: 1px solid rgba(128, 140, 165, 0.14);
  border-radius: 10px;
  padding: 12px 12px 6px;
  margin-bottom: 14px;
}

.chart-head {
  display: flex;
  align-items: center;
  gap: 8px;
  font-size: 12.5px;
  font-weight: 600;
  margin-bottom: 6px;
}

.dim {
  font-size: 11.5px;
  opacity: 0.45;
}

.share-form {
  display: flex;
  flex-direction: column;
  gap: 12px;
}

.share-row {
  display: flex;
  align-items: center;
  gap: 14px;
  font-size: 13px;
}

.share-row > span:first-child {
  width: 70px;
  opacity: 0.75;
}

.share-result {
  display: flex;
  gap: 10px;
  margin-top: 16px;
}
</style>
