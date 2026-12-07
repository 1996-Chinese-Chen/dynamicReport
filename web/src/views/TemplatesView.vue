<script setup lang="ts">
import { ref, h, onMounted, computed } from 'vue'
import { useRouter } from 'vue-router'
import {
  NButton, NIcon, NInput, NInputGroup, NDataTable, NTag, NPopconfirm, NTooltip,
  NSelect, useMessage, NEmpty, NModal, NSwitch, NCheckbox, NAlert, NDivider
} from 'naive-ui'
import type { DataTableColumns } from 'naive-ui'
import {
  AddOutline, SearchOutline, RefreshOutline, CreateOutline, TrashOutline,
  PlayCircleOutline, CopyOutline, SparklesOutline, PeopleOutline
} from '@vicons/ionicons5'
import { api, type TemplateItem, type PagedResponse, type DataSourceItem } from '@/api'

const router = useRouter()
const message = useMessage()

const loading = ref(false)
const list = ref<TemplateItem[]>([])
const total = ref(0)
const page = ref(1)
const pageSize = ref(10)
const keyword = ref('')
const dsFilter = ref<number | null>(null)
const dsOptions = ref<{ label: string; value: number }[]>([])

async function loadDs() {
  try {
    const r = await api.get<PagedResponse<DataSourceItem>>('/datasources', { pageIndex: 1, pageSize: 200 })
    dsOptions.value = r.items.map((d) => ({ label: d.name, value: d.id }))
  } catch { /* ignore */ }
}

async function load() {
  loading.value = true
  try {
    const r = await api.get<PagedResponse<TemplateItem>>('/templates', {
      pageIndex: page.value,
      pageSize: pageSize.value,
      keyword: keyword.value || undefined,
      dataSourceId: dsFilter.value ?? undefined
    })
    list.value = r.items
    total.value = r.total
  } catch (e: any) {
    message.error(e.message)
  } finally {
    loading.value = false
  }
}

onMounted(() => {
  loadDs()
  load()
})

async function remove(row: TemplateItem) {
  try {
    await api.del(`/templates/${row.id}`)
    message.success('已删除')
    load()
  } catch (e: any) {
    message.error(e.message)
  }
}

function fmt(t: string) {
  return new Date(t).toLocaleString('zh-CN', { hour12: false })
}

// ===== 授权管理 =====
const showPerm = ref(false)
const permTemplate = ref<TemplateItem | null>(null)
const permLoading = ref(false)
const permIsPublic = ref(true)
const permItems = ref<any[]>([])
const allUsers = ref<{ label: string; value: number }[]>([])
const grantUser = ref<number | null>(null)
const grantRun = ref(true)
const grantExport = ref(true)

async function openPermissions(row: TemplateItem) {
  permTemplate.value = row
  showPerm.value = true
  permLoading.value = true
  try {
    const view = await api.get<any>(`/templates/${row.id}/permissions`)
    permIsPublic.value = view.isPublic
    permItems.value = view.items || []
    if (!allUsers.value.length) {
      try {
        const users = await api.get<any[]>('/users')
        allUsers.value = users.map((u: any) => ({
          label: `${u.displayName || u.username}（${u.username}）`,
          value: u.id
        }))
      } catch { /* 非管理员看不到成员列表 */ }
    }
  } catch (e: any) {
    message.error(e.message)
  } finally {
    permLoading.value = false
  }
}

async function savePublic(v: boolean) {
  if (!permTemplate.value) return
  try {
    await api.put(`/templates/${permTemplate.value.id}/public`, { isPublic: v })
    message.success(v ? '已设为租户内公开' : '已设为私有，仅被授权成员可见')
    load()
  } catch (e: any) {
    permIsPublic.value = !v
    message.error(e.message)
  }
}

async function grant() {
  if (!permTemplate.value || !grantUser.value) return message.warning('请选择成员')
  try {
    await api.post(`/templates/${permTemplate.value.id}/permissions`, {
      userId: grantUser.value, canRun: grantRun.value, canExport: grantExport.value
    })
    message.success('已授权')
    grantUser.value = null
    openPermissions(permTemplate.value)
  } catch (e: any) {
    message.error(e.message)
  }
}

async function revoke(userId: number) {
  if (!permTemplate.value) return
  try {
    await api.del(`/templates/${permTemplate.value.id}/permissions/${userId}`)
    message.success('已收回权限')
    openPermissions(permTemplate.value)
  } catch (e: any) {
    message.error(e.message)
  }
}

const columns: DataTableColumns<TemplateItem> = [
  { title: 'ID', key: 'id', width: 62 },
  {
    title: '模板',
    key: 'name',
    minWidth: 210,
    render: (row) =>
      h('div', { style: 'display:flex;align-items:center;gap:8px;cursor:pointer', onClick: () => router.push(`/templates/${row.id}`) }, [
        h('span', { style: 'font-weight:580' }, row.name),
        row.isAiGenerated
          ? h(NTag, { size: 'tiny', type: 'warning', bordered: false }, { default: () => 'AI' })
          : null
      ])
  },
  {
    title: '编码',
    key: 'code',
    width: 190,
    render: (row) => h('code', { class: 'mono', style: 'opacity:.62' }, row.code)
  },
  { title: '数据源', key: 'dataSourceName', width: 140, ellipsis: { tooltip: true } },
  {
    title: '分类',
    key: 'category',
    width: 110,
    render: (row) => (row.category ? h(NTag, { size: 'small', bordered: false }, { default: () => row.category }) : '—')
  },
  {
    title: '参数',
    key: 'parameterCount',
    width: 80,
    render: (row) => h('span', { style: 'opacity:.65' }, `${row.parameterCount} 个`)
  },
  {
    title: '可见性',
    key: 'isPublic',
    width: 92,
    render: (row) => h(NTag, {
      size: 'small', bordered: false,
      type: row.isPublic === false ? 'warning' : 'success'
    }, { default: () => row.isPublic === false ? '私有' : '公开' })
  },
  { title: '更新时间', key: 'updatedAt', width: 168, render: (row) => h('span', { style: 'font-size:12px;opacity:.6' }, fmt(row.updatedAt)) },
  {
    title: '操作',
    key: 'actions',
    width: 190,
    render: (row) =>
      h('div', { style: 'display:flex;gap:4px' }, [
        h(NTooltip, { trigger: 'hover' }, {
          trigger: () => h(NButton, { size: 'tiny', quaternary: true, type: 'primary', onClick: () => router.push(`/run/${row.id}`) },
            { icon: () => h(NIcon, { component: PlayCircleOutline }) }),
          default: () => '运行'
        }),
        h(NTooltip, { trigger: 'hover' }, {
          trigger: () => h(NButton, { size: 'tiny', quaternary: true, onClick: () => openPermissions(row) },
            { icon: () => h(NIcon, { component: PeopleOutline }) }),
          default: () => '成员授权'
        }),
        h(NTooltip, { trigger: 'hover' }, {
          trigger: () => h(NButton, { size: 'tiny', quaternary: true, onClick: () => router.push(`/templates/${row.id}`) },
            { icon: () => h(NIcon, { component: CreateOutline }) }),
          default: () => '编辑'
        }),
        h(NPopconfirm, { onPositiveClick: () => remove(row) }, {
          trigger: () => h(NButton, { size: 'tiny', quaternary: true, type: 'error' },
            { icon: () => h(NIcon, { component: TrashOutline }) }),
          default: () => '确认删除该模板？'
        })
      ])
  }
]
</script>

<template>
  <div class="page-container">
    <div class="page-header">
      <div>
        <h2 class="page-title">报表模板</h2>
        <div class="page-subtitle">用 SQL 定义报表，参数自动识别，支持 AI 生成</div>
      </div>
      <div class="flex-row">
        <n-input-group>
          <n-input v-model:value="keyword" placeholder="搜索名称或编码" clearable style="width: 210px" @keyup.enter="load">
            <template #prefix><n-icon :component="SearchOutline" /></template>
          </n-input>
          <n-button @click="load"><template #icon><n-icon :component="SearchOutline" /></template></n-button>
        </n-input-group>
        <n-select v-model:value="dsFilter" :options="dsOptions" placeholder="全部数据源" clearable style="width: 170px" @update:value="load" />
        <n-button @click="load"><template #icon><n-icon :component="RefreshOutline" /></template></n-button>
        <n-button type="primary" @click="router.push('/templates/new')">
          <template #icon><n-icon :component="AddOutline" /></template>
          新建模板
        </n-button>
      </div>
    </div>

    <n-modal v-model:show="showPerm" preset="card" style="width: 560px"
      :title="`成员授权 · ${permTemplate?.name || ''}`">
      <div class="perm-public">
        <span>租户内公开</span>
        <n-switch v-model:value="permIsPublic" :loading="permLoading" @update:value="savePublic" />
        <span class="perm-hint">
          {{ permIsPublic ? '所有成员可查看并运行该报表' : '仅下方被授权的成员可见' }}
        </span>
      </div>

      <n-divider style="margin: 14px 0" />

      <div class="perm-grant">
        <n-select v-model:value="grantUser" :options="allUsers" filterable clearable
          placeholder="选择成员" style="flex: 1" />
        <n-checkbox v-model:checked="grantRun">可运行</n-checkbox>
        <n-checkbox v-model:checked="grantExport">可导出</n-checkbox>
        <n-button type="primary" size="small" @click="grant">授权</n-button>
      </div>

      <n-alert v-if="!allUsers.length" type="info" :bordered="false" style="margin-top: 10px">
        成员列表需要管理员权限，或当前租户还没有其他成员。
      </n-alert>

      <div class="perm-list">
        <div v-if="!permItems.length" class="perm-hint" style="padding: 16px 0">
          还没有单独授权的成员
        </div>
        <div v-for="p in permItems" :key="p.id" class="perm-item">
          <div>
            <div style="font-weight:600;font-size:13px">{{ p.displayName || p.username }}</div>
            <div class="perm-hint">{{ p.username }}</div>
          </div>
          <div class="flex-row" style="gap: 8px">
            <n-tag size="tiny" :bordered="false" :type="p.canRun ? 'success' : 'default'">
              {{ p.canRun ? '可运行' : '禁止运行' }}
            </n-tag>
            <n-tag size="tiny" :bordered="false" :type="p.canExport ? 'info' : 'default'">
              {{ p.canExport ? '可导出' : '禁止导出' }}
            </n-tag>
            <n-button text size="tiny" type="error" @click="revoke(p.userId)">收回</n-button>
          </div>
        </div>
      </div>
    </n-modal>

    <n-data-table
      :columns="columns"
      :data="list"
      :loading="loading"
      :bordered="false"
      :single-line="false"
      :pagination="{
        page, pageSize, itemCount: total, showSizePicker: true,
        pageSizes: [10, 20, 50],
        onChange: (p: number) => { page = p; load() },
        onUpdatePageSize: (ps: number) => { pageSize = ps; page = 1; load() }
      }"
      style="border-radius: 12px; overflow: hidden"
    >
      <template #empty>
        <n-empty description="还没有报表模板，点击右上角新建" style="padding: 40px 0" />
      </template>
    </n-data-table>
  </div>
</template>

<style scoped>
.perm-public {
  display: flex;
  align-items: center;
  gap: 10px;
  font-size: 13px;
}

.perm-hint {
  font-size: 11.5px;
  opacity: 0.45;
}

.perm-grant {
  display: flex;
  align-items: center;
  gap: 12px;
  flex-wrap: wrap;
  font-size: 12.5px;
}

.perm-list {
  margin-top: 12px;
  display: flex;
  flex-direction: column;
  gap: 6px;
  max-height: 260px;
  overflow: auto;
}

.perm-item {
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: 12px;
  padding: 8px 10px;
  border: 1px solid rgba(128, 140, 165, 0.14);
  border-radius: 8px;
}
</style>
