<script setup lang="ts">
import { computed, onMounted, ref, h } from 'vue'
import {
  NButton, NIcon, NSelect, NDataTable, NTag, NSpin, useMessage, NGrid, NGi
} from 'naive-ui'
import type { DataTableColumns } from 'naive-ui'
import { RefreshOutline, WarningOutline, FlashOutline, TimeOutline } from '@vicons/ionicons5'
import { api } from '@/api'

interface SlowItem {
  templateId: number
  templateName: string
  templateCode: string
  execCount: number
  avgMs: number
  maxMs: number
  p95Ms: number
  errorCount: number
  lastRowCount?: number
  lastRunAt?: string
}

interface AuditSummary {
  totalRuns: number
  successRuns: number
  failedRuns: number
  slowRuns: number
  avgMs: number
  maxMs: number
  daily: { date: string; count: number; errorCount: number; avgMs: number }[]
}

const message = useMessage()
const days = ref(7)
const threshold = ref(1000)
const loading = ref(false)
const slow = ref<SlowItem[]>([])
const summary = ref<AuditSummary | null>(null)

const dayOptions = [
  { label: '最近 7 天', value: 7 },
  { label: '最近 30 天', value: 30 },
  { label: '最近 90 天', value: 90 }
]
const thresholdOptions = [
  { label: '慢查询阈值 500ms', value: 500 },
  { label: '慢查询阈值 1s', value: 1000 },
  { label: '慢查询阈值 3s', value: 3000 },
  { label: '慢查询阈值 10s', value: 10000 }
]

async function load() {
  loading.value = true
  try {
    const [s, a] = await Promise.all([
      api.get<SlowItem[]>('/reports/audit/slow', { days: days.value, top: 30, slowThresholdMs: threshold.value }),
      api.get<AuditSummary>('/reports/audit/summary', { days: days.value, slowThresholdMs: threshold.value })
    ])
    slow.value = s
    summary.value = a
  } catch (e: any) {
    message.error(e.message)
  } finally {
    loading.value = false
  }
}

onMounted(load)

const slowColumns: DataTableColumns<SlowItem> = [
  {
    title: '报表', key: 'templateName', minWidth: 200,
    render: (row) => h('div', null, [
      h('div', { style: 'font-weight:600' }, row.templateName),
      h('div', { style: 'font-size:11px;opacity:.45' }, row.templateCode)
    ])
  },
  {
    title: '执行次数', key: 'execCount', width: 100, align: 'right',
    sorter: (a, b) => a.execCount - b.execCount
  },
  {
    title: '平均耗时', key: 'avgMs', width: 110, align: 'right',
    sorter: (a, b) => a.avgMs - b.avgMs,
    render: (row) => h(NTag, {
      type: row.avgMs >= threshold.value ? 'error' : row.avgMs >= 500 ? 'warning' : 'success',
      bordered: false, size: 'small'
    }, { default: () => `${row.avgMs} ms` })
  },
  { title: 'P95', key: 'p95Ms', width: 100, align: 'right', render: (row) => `${row.p95Ms} ms` },
  { title: '最慢', key: 'maxMs', width: 100, align: 'right', render: (row) => `${row.maxMs} ms` },
  {
    title: '失败', key: 'errorCount', width: 90, align: 'right',
    render: (row) => row.errorCount > 0
      ? h(NTag, { type: 'error', bordered: false, size: 'small' }, { default: () => row.errorCount })
      : h('span', { style: 'opacity:.3' }, '0')
  },
  { title: '最近行数', key: 'lastRowCount', width: 100, align: 'right' },
  {
    title: '最近执行', key: 'lastRunAt', width: 165,
    render: (row) => row.lastRunAt ? new Date(row.lastRunAt).toLocaleString('zh-CN') : '-'
  }
]

const dailyColumns: DataTableColumns<AuditSummary['daily'][number]> = [
  { title: '日期', key: 'date', width: 120 },
  { title: '执行次数', key: 'count', align: 'right' },
  { title: '失败', key: 'errorCount', align: 'right' },
  { title: '平均耗时', key: 'avgMs', align: 'right', render: (row) => `${row.avgMs} ms` }
]

const successRate = computed(() => {
  if (!summary.value || summary.value.totalRuns === 0) return '-'
  return `${Math.round((summary.value.successRuns / summary.value.totalRuns) * 1000) / 10}%`
})
</script>

<template>
  <div class="page-container">
    <div class="page-header">
      <div>
        <h2 class="page-title">报表审计</h2>
        <div class="page-subtitle">查看慢查询排行、执行趋势与失败情况，快速定位需要优化的报表</div>
      </div>
      <div class="flex-row">
        <n-select v-model:value="days" :options="dayOptions" size="small"
          style="width: 120px" @update:value="load" />
        <n-select v-model:value="threshold" :options="thresholdOptions" size="small"
          style="width: 170px" @update:value="load" />
        <n-button size="small" :loading="loading" @click="load">
          <template #icon><n-icon :component="RefreshOutline" /></template>
          刷新
        </n-button>
      </div>
    </div>

    <n-spin :show="loading">
      <n-grid :cols="4" :x-gap="12" style="margin-bottom: 18px">
        <n-gi>
          <div class="stat-card">
            <div class="stat-icon blue"><n-icon :component="TimeOutline" :size="18" /></div>
            <div>
              <div class="stat-value">{{ summary?.totalRuns ?? 0 }}</div>
              <div class="stat-label">执行总次数</div>
            </div>
          </div>
        </n-gi>
        <n-gi>
          <div class="stat-card">
            <div class="stat-icon green"><n-icon :component="FlashOutline" :size="18" /></div>
            <div>
              <div class="stat-value">{{ summary?.avgMs ?? 0 }}<span class="unit">ms</span></div>
              <div class="stat-label">平均耗时（最慢 {{ summary?.maxMs ?? 0 }}ms）</div>
            </div>
          </div>
        </n-gi>
        <n-gi>
          <div class="stat-card">
            <div class="stat-icon orange"><n-icon :component="WarningOutline" :size="18" /></div>
            <div>
              <div class="stat-value">{{ summary?.slowRuns ?? 0 }}</div>
              <div class="stat-label">慢查询（≥ {{ threshold }}ms）</div>
            </div>
          </div>
        </n-gi>
        <n-gi>
          <div class="stat-card">
            <div class="stat-icon teal">
              <div class="rate">{{ successRate }}</div>
            </div>
            <div>
              <div class="stat-value">{{ summary?.failedRuns ?? 0 }}</div>
              <div class="stat-label">失败次数</div>
            </div>
          </div>
        </n-gi>
      </n-grid>

      <div class="panel">
        <div class="panel-head">慢查询排行</div>
        <n-data-table :columns="slowColumns" :data="slow" :bordered="false" size="small"
          :single-line="false" :scroll-x="1100" :max-height="420" />
      </div>

      <div class="panel">
        <div class="panel-head">每日执行趋势</div>
        <n-data-table :columns="dailyColumns" :data="summary?.daily || []" :bordered="false"
          size="small" :single-line="false" :max-height="320" />
      </div>
    </n-spin>
  </div>
</template>

<style scoped>
.stat-card {
  display: flex;
  align-items: center;
  gap: 12px;
  border: 1px solid rgba(128, 140, 165, 0.14);
  border-radius: 12px;
  padding: 14px 16px;
  background: rgba(128, 140, 165, 0.035);
}

.stat-icon {
  width: 38px;
  height: 38px;
  border-radius: 10px;
  display: flex;
  align-items: center;
  justify-content: center;
}

.stat-icon.blue { background: rgba(47, 92, 255, 0.12); color: #2F5CFF; }
.stat-icon.green { background: rgba(34, 197, 94, 0.12); color: #16A34A; }
.stat-icon.orange { background: rgba(245, 158, 11, 0.14); color: #D97706; }
.stat-icon.teal { background: rgba(0, 184, 169, 0.12); color: #00A99B; }

.rate {
  font-size: 12px;
  font-weight: 700;
}

.stat-value {
  font-size: 20px;
  font-weight: 700;
  line-height: 1.1;
  font-variant-numeric: tabular-nums;
}

.unit {
  font-size: 11px;
  opacity: 0.5;
  margin-left: 2px;
}

.stat-label {
  font-size: 11px;
  opacity: 0.5;
  margin-top: 3px;
}

.panel {
  border: 1px solid rgba(128, 140, 165, 0.14);
  border-radius: 12px;
  padding: 12px 14px 14px;
  margin-bottom: 16px;
  background: rgba(128, 140, 165, 0.025);
}

.panel-head {
  font-size: 13px;
  font-weight: 650;
  margin-bottom: 10px;
}
</style>
