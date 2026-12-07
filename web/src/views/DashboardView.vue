<script setup lang="ts">
import { onMounted, ref, computed } from 'vue'
import { useRouter } from 'vue-router'
import { NCard, NGrid, NGi, NIcon, NStatistic, NButton, NSkeleton, NTag, NProgress } from 'naive-ui'
import {
  ServerOutline, DocumentTextOutline, PlayCircleOutline, TimeOutline,
  ArrowForwardOutline, SparklesOutline
} from '@vicons/ionicons5'
import { api, type DataSourceItem, type TemplateItem, type ExecutionLogItem, type PagedResponse } from '@/api'
import { useAuthStore } from '@/stores/auth'

const router = useRouter()
const auth = useAuthStore()

const loading = ref(true)
const dsCount = ref(0)
const tplCount = ref(0)
const runCount = ref(0)
const avgMs = ref(0)
const recentLogs = ref<ExecutionLogItem[]>([])
const recentTpls = ref<TemplateItem[]>([])

async function load() {
  loading.value = true
  try {
    const [ds, tpls, logs] = await Promise.all([
      api.get<PagedResponse<DataSourceItem>>('/datasources', { pageIndex: 1, pageSize: 1 }),
      api.get<PagedResponse<TemplateItem>>('/templates', { pageIndex: 1, pageSize: 5 }),
      api.get<PagedResponse<ExecutionLogItem>>('/logs/executions', { pageIndex: 1, pageSize: 8 })
    ])
    dsCount.value = ds.total
    tplCount.value = tpls.total
    recentTpls.value = tpls.items
    runCount.value = logs.total
    recentLogs.value = logs.items

    const ok = logs.items.filter((l) => l.status === 'Success')
    avgMs.value = ok.length ? Math.round(ok.reduce((s, l) => s + (l.executionTimeMs || 0), 0) / ok.length) : 0
  } catch {
    /* 首屏失败不阻塞 */
  } finally {
    loading.value = false
  }
}

onMounted(load)

const greeting = computed(() => {
  const h = new Date().getHours()
  if (h < 6) return '凌晨好'
  if (h < 12) return '上午好'
  if (h < 14) return '中午好'
  if (h < 18) return '下午好'
  return '晚上好'
})

const stats = computed(() => [
  { key: 'ds', label: '数据源', value: dsCount.value, icon: ServerOutline, color: '#2F5CFF', suffix: '个' },
  { key: 'tpl', label: '报表模板', value: tplCount.value, icon: DocumentTextOutline, color: '#7D4BFF', suffix: '张' },
  { key: 'run', label: '累计执行', value: runCount.value, icon: PlayCircleOutline, color: '#12B886', suffix: '次' },
  { key: 'avg', label: '平均耗时', value: avgMs.value, icon: TimeOutline, color: '#F59F00', suffix: 'ms' }
])

function statusType(s: string) {
  return s === 'Success' ? 'success' : s === 'Failed' ? 'error' : 'default'
}

function fmtTime(t: string) {
  return new Date(t).toLocaleString('zh-CN', { hour12: false })
}
</script>

<template>
  <div class="page-container">
    <div class="hero">
      <div class="hero-left">
        <h2 class="hero-title">{{ greeting }}，{{ auth.user?.displayName || auth.user?.username }}</h2>
        <p class="hero-desc">
          当前租户
          <span class="tenant-chip">{{ auth.user?.tenantName || '平台管理' }}</span>
          的数据概览
        </p>
      </div>
      <div class="hero-actions">
        <n-button type="primary" size="medium" @click="router.push('/templates')">
          <template #icon><n-icon :component="DocumentTextOutline" /></template>
          新建报表
        </n-button>
        <n-button size="medium" @click="router.push('/run')">
          <template #icon><n-icon :component="PlayCircleOutline" /></template>
          运行报表
        </n-button>
      </div>
    </div>

    <div class="stat-grid">
      <n-card v-for="s in stats" :key="s.key" class="stat-card" :bordered="false" size="small">
        <div class="stat-inner">
          <div class="stat-icon" :style="{ background: s.color + '14', color: s.color }">
            <n-icon :component="s.icon" :size="21" />
          </div>
          <div class="stat-body">
            <div class="stat-label">{{ s.label }}</div>
            <div class="stat-value">
              <n-skeleton v-if="loading" text width="54px" :height="26" />
              <template v-else>
                {{ s.value }}<span class="stat-suffix">{{ s.suffix }}</span>
              </template>
            </div>
          </div>
        </div>
      </n-card>
    </div>

    <n-grid :cols="24" :x-gap="16" responsive="screen" item-responsive>
      <n-gi :span="24" :l="14">
        <n-card title="最近执行" :bordered="false" class="panel" size="small">
          <template #header-extra>
            <n-button text type="primary" @click="router.push('/logs')">
              查看全部 <n-icon :component="ArrowForwardOutline" style="vertical-align: -2px" />
            </n-button>
          </template>

          <div v-if="loading" class="empty-hint">加载中…</div>
          <div v-else-if="!recentLogs.length" class="empty-hint">
            还没有执行记录，去
            <a @click="router.push('/run')">运行一张报表</a>
          </div>
          <div v-else class="log-list">
            <div v-for="l in recentLogs" :key="l.id" class="log-row">
              <div class="log-main">
                <span class="log-name">{{ l.templateName || '已删除模板' }}</span>
                <span class="log-code mono">{{ l.templateCode }}</span>
              </div>
              <div class="log-meta">
                <n-tag size="tiny" :type="statusType(l.status)" :bordered="false">
                  {{ l.status === 'Success' ? '成功' : l.status === 'Failed' ? '失败' : l.status }}
                </n-tag>
                <span class="log-dim">{{ l.rowCount ?? 0 }} 行</span>
                <span class="log-dim">{{ l.executionTimeMs ?? 0 }}ms</span>
                <span class="log-time">{{ fmtTime(l.executedAt) }}</span>
              </div>
            </div>
          </div>
        </n-card>
      </n-gi>

      <n-gi :span="24" :l="10">
        <n-card title="快捷入口" :bordered="false" class="panel" size="small">
          <div class="quick-grid">
            <div class="quick-item" @click="router.push('/datasources')">
              <n-icon :component="ServerOutline" :size="20" />
              <span>配置数据源</span>
            </div>
            <div class="quick-item" @click="router.push('/templates')">
              <n-icon :component="DocumentTextOutline" :size="20" />
              <span>编写模板</span>
            </div>
            <div class="quick-item" @click="router.push('/ai')">
              <n-icon :component="SparklesOutline" :size="20" />
              <span>AI 配置</span>
            </div>
            <div class="quick-item" @click="router.push('/mcp')">
              <n-icon :component="PlayCircleOutline" :size="20" />
              <span>MCP 接入</span>
            </div>
          </div>

          <div class="section-label">最近模板</div>
          <div v-if="loading" class="empty-hint">加载中…</div>
          <div v-else-if="!recentTpls.length" class="empty-hint">暂无模板</div>
          <div v-else class="tpl-list">
            <div v-for="t in recentTpls" :key="t.id" class="tpl-row" @click="router.push(`/templates/${t.id}`)">
              <span class="tpl-name">{{ t.name }}</span>
              <n-tag v-if="t.isAiGenerated" size="tiny" type="warning" :bordered="false">AI</n-tag>
              <span class="log-dim">{{ t.parameterCount }} 参数</span>
            </div>
          </div>
        </n-card>
      </n-gi>
    </n-grid>
  </div>
</template>

<style scoped>
.hero {
  display: flex;
  align-items: flex-start;
  justify-content: space-between;
  gap: 16px;
  margin-bottom: 22px;
  flex-wrap: wrap;
}

.hero-title {
  font-size: 25px;
  font-weight: 700;
  margin: 0 0 6px;
  letter-spacing: -0.025em;
}

.hero-desc {
  margin: 0;
  font-size: 13.5px;
  opacity: 0.62;
}

.tenant-chip {
  display: inline-block;
  padding: 1px 8px;
  border-radius: 5px;
  background: rgba(47, 92, 255, 0.1);
  color: #2f5cff;
  font-weight: 550;
}

.hero-actions {
  display: flex;
  gap: 10px;
}

.stat-card {
  border-radius: 12px;
  box-shadow: 0 1px 2px rgba(16, 24, 40, 0.04), 0 4px 14px rgba(16, 24, 40, 0.05);
  transition: transform 0.18s, box-shadow 0.18s;
}

.stat-card:hover {
  transform: translateY(-2px);
  box-shadow: 0 4px 10px rgba(16, 24, 40, 0.06), 0 12px 28px rgba(16, 24, 40, 0.08);
}

.stat-inner {
  display: flex;
  align-items: center;
  gap: 13px;
}

.stat-icon {
  width: 42px;
  height: 42px;
  border-radius: 11px;
  display: flex;
  align-items: center;
  justify-content: center;
  flex: none;
}

.stat-label {
  font-size: 12.5px;
  opacity: 0.6;
  margin-bottom: 2px;
}

.stat-value {
  font-size: 24px;
  font-weight: 700;
  line-height: 1.15;
  letter-spacing: -0.02em;
}

.stat-suffix {
  font-size: 12px;
  font-weight: 500;
  opacity: 0.45;
  margin-left: 3px;
}

.panel {
  border-radius: 12px;
  box-shadow: 0 1px 2px rgba(16, 24, 40, 0.04), 0 4px 14px rgba(16, 24, 40, 0.05);
  height: 100%;
}

.empty-hint {
  padding: 26px 0;
  text-align: center;
  font-size: 13px;
  opacity: 0.5;
}

.empty-hint a {
  color: #2f5cff;
  cursor: pointer;
}

.log-list {
  display: flex;
  flex-direction: column;
}

.log-row {
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: 12px;
  padding: 11px 2px;
  border-bottom: 1px solid rgba(128, 140, 165, 0.1);
}

.log-row:last-child {
  border-bottom: none;
}

.log-main {
  display: flex;
  align-items: baseline;
  gap: 9px;
  min-width: 0;
}

.log-name {
  font-size: 13.5px;
  font-weight: 550;
  white-space: nowrap;
  overflow: hidden;
  text-overflow: ellipsis;
}

.log-code {
  opacity: 0.38;
  font-size: 11px;
}

.log-meta {
  display: flex;
  align-items: center;
  gap: 12px;
  flex: none;
}

.log-dim {
  font-size: 11.5px;
  opacity: 0.45;
}

.log-time {
  font-size: 11.5px;
  opacity: 0.38;
  min-width: 132px;
  text-align: right;
}

.quick-grid {
  display: grid;
  grid-template-columns: 1fr 1fr;
  gap: 10px;
  margin-bottom: 20px;
}

.quick-item {
  display: flex;
  align-items: center;
  gap: 9px;
  padding: 13px 14px;
  border-radius: 10px;
  background: rgba(128, 140, 165, 0.07);
  cursor: pointer;
  font-size: 13px;
  font-weight: 500;
  transition: background 0.18s, transform 0.18s;
}

.quick-item:hover {
  background: rgba(47, 92, 255, 0.1);
  color: #2f5cff;
  transform: translateY(-1px);
}

.section-label {
  font-size: 11.5px;
  font-weight: 600;
  opacity: 0.45;
  letter-spacing: 0.05em;
  margin-bottom: 10px;
}

.tpl-list {
  display: flex;
  flex-direction: column;
}

.tpl-row {
  display: flex;
  align-items: center;
  gap: 9px;
  padding: 9px 4px;
  border-radius: 7px;
  cursor: pointer;
  transition: background 0.16s;
}

.tpl-row:hover {
  background: rgba(128, 140, 165, 0.08);
}

.tpl-name {
  font-size: 13px;
  flex: 1;
  white-space: nowrap;
  overflow: hidden;
  text-overflow: ellipsis;
}
</style>
