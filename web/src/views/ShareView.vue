<script setup lang="ts">
import { computed, onMounted, ref, h } from 'vue'
import { useRoute } from 'vue-router'
import {
  NButton, NIcon, NInput, NSpin, NDataTable, NTag, NEmpty, NAlert, NSelect, useMessage
} from 'naive-ui'
import type { DataTableColumns } from 'naive-ui'
import { DownloadOutline, PlayCircleOutline, LockClosedOutline } from '@vicons/ionicons5'
import { api, type ReportResult } from '@/api'
import ReportChart, { type ChartConfig } from '@/components/ReportChart.vue'

const route = useRoute()
const message = useMessage()
const token = String(route.params.token || '')

interface ShareInfo {
  templateId: number
  templateName: string
  templateCode: string
  description?: string
  allowExport: boolean
  expiresAt?: string
  viewCount: number
  maxViews: number
  requiresPassword: boolean
  chartConfig?: string
  sheetConfigs?: string
}

const loading = ref(true)
const running = ref(false)
const info = ref<ShareInfo | null>(null)
const password = ref('')
const needPassword = ref(false)
const error = ref('')
const result = ref<ReportResult | null>(null)
const pageIndex = ref(1)
const pageSize = ref(20)

const parsedChart = computed<ChartConfig | null>(() => {
  const raw = info.value?.chartConfig
  if (!raw) return null
  try {
    const cfg = JSON.parse(raw)
    return cfg?.dimension && cfg?.measures?.length ? cfg : null
  } catch { return null }
})

async function resolve() {
  loading.value = true
  error.value = ''
  try {
    const r: any = await api.get(`/share/${token}`, { password: password.value || undefined })
    // 需要密码时后端返回 success=false + errorCode，axios 封装会抛错，这里兜底处理
    info.value = r
    needPassword.value = false
  } catch (e: any) {
    const msg = String(e.message || '')
    if (msg.includes('密码')) {
      needPassword.value = true
      if (password.value) message.error('访问密码不正确')
    } else {
      error.value = msg
    }
  } finally {
    loading.value = false
  }
}

/** 校验密码 / 进入分享后自动取数 */
async function enter() {
  await resolve()
  if (info.value && !result.value) await run()
}

async function run(resetPage = true) {
  if (resetPage) pageIndex.value = 1
  running.value = true
  try {
    result.value = await api.post<ReportResult>(`/share/${token}/run`, {
      password: password.value || null,
      format: 'Json',
      pageSize: pageSize.value,
      pageIndex: pageIndex.value
    })
  } catch (e: any) {
    message.error(e.message)
  } finally {
    running.value = false
  }
}

async function exportFile(format: 'Excel' | 'Csv') {
  try {
    const r = await api.post<ReportResult>(`/share/${token}/run`, {
      password: password.value || null,
      format,
      pageSize: 0,
      pageIndex: 1
    })
    if (r.downloadUrl) {
      const a = document.createElement('a')
      a.href = r.downloadUrl
      a.download = ''
      a.click()
    }
  } catch (e: any) {
    message.error(e.message)
  }
}

const columnTitleMap = computed<Record<string, string>>(() => {
  const map: Record<string, string> = {}
  try {
    const cfg = JSON.parse(info.value?.sheetConfigs || '{}')
    const cols = cfg?.sheets?.[0]?.columns || []
    for (const c of cols) if (c?.field) map[String(c.field)] = c.title || String(c.field)
  } catch {
    /* 配置缺失时回退英文列名 */
  }
  return map
})

const columns = computed<DataTableColumns<any>>(() => {
  if (!result.value) return []
  return result.value.columns.map((c) => ({
    title: columnTitleMap.value[c] || c,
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

onMounted(enter)
</script>

<template>
  <div class="share-page">
    <div class="share-card">
      <n-spin :show="loading">
        <div v-if="error" class="share-error">
          <n-empty :description="error">
            <template #icon><n-icon :component="LockClosedOutline" /></template>
          </n-empty>
        </div>

        <div v-else-if="needPassword" class="share-lock">
          <n-icon :component="LockClosedOutline" :size="38" style="opacity: .4" />
          <h3>该分享需要访问密码</h3>
          <n-input
            v-model:value="password"
            type="password"
            placeholder="请输入访问密码"
            style="width: 240px; margin-top: 12px"
            @keyup.enter="enter"
          />
          <n-button type="primary" style="margin-top: 14px" :loading="loading" @click="enter">进入</n-button>
        </div>

        <template v-else-if="info">
          <div class="share-head">
            <div>
              <h2>{{ info.templateName }}</h2>
              <div class="share-meta">
                <n-tag size="small" :bordered="false" type="info">{{ info.templateCode }}</n-tag>
                <span v-if="info.expiresAt">有效期至 {{ new Date(info.expiresAt).toLocaleString('zh-CN') }}</span>
                <span v-if="info.maxViews > 0">已访问 {{ info.viewCount }} / {{ info.maxViews }}</span>
              </div>
            </div>
            <div class="flex-row">
              <n-button :loading="running" @click="run()">
                <template #icon><n-icon :component="PlayCircleOutline" /></template>
                刷新数据
              </n-button>
              <n-button v-if="info.allowExport" @click="exportFile('Excel')">
                <template #icon><n-icon :component="DownloadOutline" /></template>
                Excel
              </n-button>
              <n-button v-if="info.allowExport" @click="exportFile('Csv')">CSV</n-button>
            </div>
          </div>

          <n-alert v-if="info.description" type="default" :bordered="false" style="margin-bottom: 14px">
            {{ info.description }}
          </n-alert>

          <template v-if="result">
            <div class="share-stats">
              <n-tag type="success" :bordered="false" size="small">{{ result.totalCount }} 行</n-tag>
              <span class="dim">耗时 {{ result.executionTimeMs }}ms</span>
              <n-select
                v-model:value="pageSize"
                size="small"
                style="width: 110px; margin-left: auto"
                :options="[{ label: '20 条/页', value: 20 }, { label: '50 条/页', value: 50 }, { label: '100 条/页', value: 100 }, { label: '200 条/页', value: 200 }, { label: '全部', value: 0 }]"
                @update:value="run(true)"
              />
            </div>

            <div v-if="parsedChart" class="chart-box">
              <report-chart :config="parsedChart" :rows="result.rows" :height="320" />
            </div>

            <n-data-table
              :columns="columns"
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
            />
          </template>
          <n-spin v-else :show="running" style="min-height: 160px" />
        </template>
      </n-spin>
    </div>
    <div class="share-footer">Powered by Dynamic Report</div>
  </div>
</template>

<style scoped>
.share-page {
  min-height: 100vh;
  background: linear-gradient(160deg, #f5f7fb, #eef2fa 55%, #e9eefb);
  padding: 34px 18px 18px;
  box-sizing: border-box;
}

.share-card {
  max-width: 1180px;
  margin: 0 auto;
  background: #fff;
  border-radius: 16px;
  padding: 22px 24px 26px;
  box-shadow: 0 14px 40px rgba(35, 55, 100, 0.1);
  min-height: 220px;
}

.share-head {
  display: flex;
  align-items: flex-start;
  justify-content: space-between;
  gap: 16px;
  flex-wrap: wrap;
  margin-bottom: 14px;
}

.share-head h2 {
  margin: 0 0 6px;
  font-size: 20px;
  letter-spacing: -0.01em;
}

.share-meta {
  display: flex;
  align-items: center;
  gap: 12px;
  font-size: 11.5px;
  opacity: 0.55;
  flex-wrap: wrap;
}

.share-stats {
  display: flex;
  align-items: center;
  gap: 10px;
  margin-bottom: 10px;
}

.chart-box {
  border: 1px solid rgba(120, 135, 165, 0.16);
  border-radius: 12px;
  padding: 10px 10px 2px;
  margin-bottom: 14px;
}

.share-lock,
.share-error {
  display: flex;
  flex-direction: column;
  align-items: center;
  justify-content: center;
  padding: 50px 0;
}

.share-lock h3 {
  margin: 14px 0 0;
  font-size: 16px;
  font-weight: 600;
}

.share-footer {
  text-align: center;
  font-size: 11px;
  opacity: 0.35;
  margin-top: 14px;
}

.dim {
  font-size: 11.5px;
  opacity: 0.45;
}
</style>
