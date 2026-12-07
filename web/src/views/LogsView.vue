<script setup lang="ts">
import { ref, onMounted, h, computed } from 'vue'
import {
  NButton, NIcon, NDataTable, NSelect, NTag, NEmpty, NPagination, NInput,
  NModal, NDescriptions, NDescriptionsItem, NAlert, NText, useMessage
} from 'naive-ui'
import type { DataTableColumns } from 'naive-ui'
import { RefreshOutline, SearchOutline, TimeOutline, DocumentTextOutline } from '@vicons/ionicons5'
import { api, type PagedResponse, type ExecutionLogItem } from '@/api'
import { useAuthStore } from '@/stores/auth'

const message = useMessage()
const auth = useAuthStore()
const loading = ref(false)
const list = ref<ExecutionLogItem[]>([])
const total = ref(0)
const pageIndex = ref(1)
const pageSize = ref(20)
const status = ref<string | null>(null)
const templateId = ref<string | null>(null)
const templateOptions = ref<{ label: string; value: string }[]>([])
// 平台超管可按租户过滤，null 表示全部租户
const tenantFilter = ref<number | null>(null)
const tenantOptions = ref<{ label: string; value: number }[]>([])

const showDetail = ref(false)
const detail = ref<ExecutionLogItem | null>(null)

const statusOptions = [
  { label: '全部状态', value: '' },
  { label: '成功', value: 'Success' },
  { label: '失败', value: 'Failed' }
]

async function loadTenants() {
  if (!auth.isSuperAdmin) return
  try {
    const res = await api.get<PagedResponse<any>>('/tenants', { pageIndex: 1, pageSize: 200 })
    tenantOptions.value = res.items.map((t: any) => ({ label: `${t.name} (${t.code})`, value: t.id }))
  } catch {
    /* 忽略 */
  }
}

async function loadTemplates() {
  try {
    const res = await api.get<PagedResponse<any>>('/templates', { pageIndex: 1, pageSize: 300 })
    templateOptions.value = res.items.map((t: any) => ({ label: `${t.name} (${t.code})`, value: String(t.id) }))
  } catch {
    /* 忽略 */
  }
}

async function load() {
  loading.value = true
  try {
    const res = await api.get<PagedResponse<ExecutionLogItem>>('/logs/executions', {
      pageIndex: pageIndex.value,
      pageSize: pageSize.value,
      status: status.value || undefined,
      templateId: templateId.value ? Number(templateId.value) : undefined,
      tenantId: auth.isSuperAdmin ? tenantFilter.value ?? undefined : undefined
    })
    list.value = res.items
    total.value = res.total
  } catch (e: any) {
    message.error(e.message)
  } finally {
    loading.value = false
  }
}

onMounted(() => {
  loadTemplates()
  loadTenants()
  load()
})

function search() {
  pageIndex.value = 1
  load()
}

function fmt(s: string) {
  if (!s) return '—'
  const d = new Date(s)
  return `${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, '0')}-${String(d.getDate()).padStart(2, '0')} ${String(d.getHours()).padStart(2, '0')}:${String(d.getMinutes()).padStart(2, '0')}:${String(d.getSeconds()).padStart(2, '0')}`
}

function openDetail(row: ExecutionLogItem) {
  detail.value = row
  showDetail.value = true
}

const statusLabel = (s: string) => (s === 'Success' ? '成功' : s === 'Failed' ? '失败' : s)

const columns = computed<DataTableColumns<ExecutionLogItem>>(() => {
  const cols: DataTableColumns<ExecutionLogItem> = [
  {
    title: '执行时间',
    key: 'executedAt',
    width: 180,
    render: (row) => h('span', { class: 'mono-12' }, fmt(row.executedAt))
  },
  {
    title: '报表',
    key: 'templateName',
    minWidth: 200,
    render: (row) => h('div', { class: 'tpl-cell' }, [
      h('div', { class: 'tpl-ic' }, h(NIcon, { size: 14 }, { default: () => h(DocumentTextOutline) })),
      h('div', null, [
        h('div', { class: 'tpl-name' }, row.templateName || `#${row.templateId}`),
        h('div', { class: 'tpl-code' }, row.templateCode || '')
      ])
    ])
  },
  {
    title: '执行人',
    key: 'executedByName',
    width: 130,
    render: (row) => h('span', null, row.executedByName || '—')
  },
  {
    title: '状态',
    key: 'status',
    width: 100,
    render: (row) => h(NTag, {
      size: 'small', bordered: false, type: row.status === 'Success' ? 'success' : 'error'
    }, { default: () => statusLabel(row.status) })
  },
  {
    title: '行数',
    key: 'rowCount',
    width: 90,
    align: 'right',
    render: (row) => h('span', { class: 'mono-12' }, row.rowCount ?? '—')
  },
  {
    title: '耗时',
    key: 'executionTimeMs',
    width: 100,
    align: 'right',
    render: (row) => h('span', { class: 'mono-12' }, row.executionTimeMs != null ? `${row.executionTimeMs} ms` : '—')
  },
  {
    title: '格式',
    key: 'outputFormat',
    width: 90,
    render: (row) => h(NTag, { size: 'tiny', bordered: false, type: 'default' },
      { default: () => row.outputFormat || '—' })
  },
  {
    title: '',
    key: 'detail',
    width: 80,
    render: (row) => h(NButton, { size: 'tiny', quaternary: true, onClick: () => openDetail(row) },
      { default: () => '详情' })
  }
  ]

  // 超管跨租户查看时插入租户列
  if (auth.isSuperAdmin) {
    cols.splice(1, 0, {
      title: '租户',
      key: 'tenantName',
      width: 150,
      render: (row: ExecutionLogItem) => h('span', { class: 'tenant-tag' }, row.tenantName || `#${row.tenantId}`)
    })
  }
  return cols
})
</script>

<template>
  <div class="page-container">
    <div class="page-header">
      <div>
        <h2 class="page-title">执行日志</h2>
        <div class="page-subtitle">每一次报表执行都会被记录，方便追溯与排查</div>
      </div>
      <div class="flex-row">
        <n-select
          v-if="auth.isSuperAdmin"
          v-model:value="tenantFilter"
          :options="tenantOptions"
          placeholder="全部租户"
          clearable
          style="width: 190px"
          @update:value="search"
        />
        <n-select
          v-model:value="status"
          :options="statusOptions"
          style="width: 130px"
          @update:value="search"
        />
        <n-select
          v-if="!auth.isSuperAdmin"
          v-model:value="templateId"
          :options="templateOptions"
          placeholder="全部报表"
          clearable
          filterable
          style="width: 220px"
          @update:value="search"
        />
        <n-button @click="load">
          <template #icon><n-icon :component="RefreshOutline" /></template>
          刷新
        </n-button>
      </div>
    </div>

    <n-data-table
      :columns="columns"
      :data="list"
      :loading="loading"
      :bordered="false"
      :single-line="false"
      :row-key="(r: ExecutionLogItem) => r.id"
      :scroll-x="1000"
      class="card-table"
    >
      <template #empty>
        <n-empty description="暂无执行记录" style="padding: 50px 0" />
      </template>
    </n-data-table>

    <div class="pager">
      <n-pagination
        v-model:page="pageIndex"
        :page-size="pageSize"
        :item-count="total"
        @update:page="load"
      />
    </div>

    <n-modal v-model:show="showDetail" preset="card" style="width: 620px" :bordered="false" title="执行详情">
      <template v-if="detail">
        <n-alert v-if="detail.status !== 'Success'" type="error" :bordered="false" style="margin-bottom: 16px">
          {{ detail.errorMessage || '执行失败' }}
        </n-alert>
        <n-descriptions :column="2" label-placement="left" bordered size="small">
          <n-descriptions-item v-if="auth.isSuperAdmin" label="租户">
            {{ detail.tenantName || `#${detail.tenantId}` }}
          </n-descriptions-item>
          <n-descriptions-item label="报表名称">{{ detail.templateName || '—' }}</n-descriptions-item>
          <n-descriptions-item label="报表编码">{{ detail.templateCode || '—' }}</n-descriptions-item>
          <n-descriptions-item label="执行人">{{ detail.executedByName || '—' }}</n-descriptions-item>
          <n-descriptions-item label="状态">
            <n-tag size="small" :bordered="false" :type="detail.status === 'Success' ? 'success' : 'error'">
              {{ statusLabel(detail.status) }}
            </n-tag>
          </n-descriptions-item>
          <n-descriptions-item label="返回行数">{{ detail.rowCount ?? '—' }}</n-descriptions-item>
          <n-descriptions-item label="执行耗时">
            {{ detail.executionTimeMs != null ? detail.executionTimeMs + ' ms' : '—' }}
          </n-descriptions-item>
          <n-descriptions-item label="输出格式">{{ detail.outputFormat || '—' }}</n-descriptions-item>
          <n-descriptions-item label="执行时间">{{ fmt(detail.executedAt) }}</n-descriptions-item>
        </n-descriptions>
      </template>
      <template #footer>
        <div style="display:flex;justify-content:flex-end">
          <n-button @click="showDetail = false">关闭</n-button>
        </div>
      </template>
    </n-modal>
  </div>
</template>

<style scoped>
.card-table {
  border-radius: 12px;
  overflow: hidden;
  background: var(--n-color);
}

:deep(.mono-12) {
  font-family: 'JetBrains Mono', 'Cascadia Code', Consolas, monospace;
  font-size: 12px;
}

:deep(.tpl-cell) {
  display: flex;
  align-items: center;
  gap: 9px;
}

:deep(.tpl-ic) {
  width: 26px;
  height: 26px;
  flex: none;
  border-radius: 7px;
  background: rgba(47, 92, 255, 0.09);
  color: #2f5cff;
  display: flex;
  align-items: center;
  justify-content: center;
}

:deep(.tpl-name) {
  font-weight: 560;
  font-size: 13px;
}

:deep(.tpl-code) {
  font-size: 11px;
  opacity: 0.42;
  font-family: 'JetBrains Mono', Consolas, monospace;
}

.pager {
  display: flex;
  justify-content: flex-end;
  margin-top: 16px;
}
</style>
