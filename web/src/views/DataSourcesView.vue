<script setup lang="ts">
import { ref, computed, onMounted, h } from 'vue'
import {
  NButton, NIcon, NInput, NDataTable, NModal, NForm, NFormItem,
  NSelect, NInputGroup, NDrawer, NDrawerContent, NTag, NTree, NEmpty,
  NPopconfirm, NSwitch, useMessage, NSpin, NText, NTooltip
} from 'naive-ui'
import type { DataTableColumns, TreeOption } from 'naive-ui'
import {
  AddOutline, RefreshOutline, SearchOutline, TrashOutline, CreateOutline,
  FlashOutline, SyncOutline, ServerOutline, LayersOutline
} from '@vicons/ionicons5'
import {
  api, DB_TYPES, type DataSourceItem, type MetadataTree, type PagedResponse
} from '@/api'
import { useAuthStore } from '@/stores/auth'

const message = useMessage()
const auth = useAuthStore()

const loading = ref(false)
const list = ref<DataSourceItem[]>([])
const total = ref(0)
const page = ref(1)
const pageSize = ref(10)
const keyword = ref('')

const showModal = ref(false)
const saving = ref(false)
const testing = ref(false)
const testResult = ref<{ ok: boolean; msg: string } | null>(null)
const editing = ref<any>({ id: null, name: '', dbType: 0, connectionString: '', description: '', isActive: true })

const showMeta = ref(false)
const metaLoading = ref(false)
const meta = ref<MetadataTree | null>(null)
const metaDsName = ref('')
const metaTree = ref<TreeOption[]>([])
const metaTab = ref<'tables' | 'views' | 'functions' | 'procedures'>('tables')
const refreshing = ref<number | null>(null)

const metaTabs = computed(() => {
  const m = meta.value
  return [
    { key: 'tables', label: '表', count: m?.tableCount || 0 },
    { key: 'views', label: '视图', count: m?.viewCount || 0 },
    { key: 'functions', label: '函数', count: m?.functionCount || 0 },
    { key: 'procedures', label: '存储过程', count: m?.procedureCount || 0 }
  ] as const
})

const currentNames = computed<string[]>(() => {
  const m = meta.value
  if (!m) return []
  return metaTab.value === 'views' ? m.views || []
    : metaTab.value === 'functions' ? m.functions || []
    : metaTab.value === 'procedures' ? m.procedures || []
    : []
})

const currentTabLabel = computed(() =>
  metaTabs.value.find((t) => t.key === metaTab.value)?.label || '')

async function load() {
  loading.value = true
  try {
    const r = await api.get<PagedResponse<DataSourceItem>>('/datasources', {
      pageIndex: page.value,
      pageSize: pageSize.value,
      keyword: keyword.value || undefined
    })
    list.value = r.items
    total.value = r.total
  } catch (e: any) {
    message.error(e.message)
  } finally {
    loading.value = false
  }
}

onMounted(load)

function openCreate() {
  editing.value = { id: null, name: '', dbType: 0, connectionString: '', description: '', isActive: true }
  testResult.value = null
  showModal.value = true
}

function openEdit(row: DataSourceItem) {
  editing.value = {
    id: row.id,
    name: row.name,
    dbType: row.dbType,
    connectionString: '',
    description: row.description,
    isActive: row.isActive,
    _masked: true
  }
  testResult.value = null
  showModal.value = true
}

const connPlaceholder: Record<number, string> = {
  0: 'Host=localhost;Port=5432;Database=mydb;Username=postgres;Password=xxx',
  1: 'Server=localhost;Port=3306;Database=mydb;Uid=root;Pwd=xxx;',
  2: 'Server=localhost;Database=mydb;User Id=sa;Password=xxx;TrustServerCertificate=True',
  3: 'Data Source=localhost:1521/ORCL;User Id=system;Password=xxx;',
  4: 'Data Source=/path/to/file.db',
  5: 'Server=localhost;Port=5236;Database=mydb;User Id=SYSDBA;Password=xxx;',
  6: 'Server=localhost;Port=54321;Database=mydb;User Id=system;Password=xxx;'
}

async function doTest() {
  if (!editing.value.connectionString) {
    message.warning('请先填写连接字符串')
    return
  }
  testing.value = true
  testResult.value = null
  try {
    const r = await api.post<any>('/datasources/test-connection', {
      dbType: editing.value.dbType,
      connectionString: editing.value.connectionString
    })
    testResult.value = r.success
      ? { ok: true, msg: r.serverVersion || '连接成功' }
      : { ok: false, msg: r.errorMessage || '连接失败' }
  } catch (e: any) {
    testResult.value = { ok: false, msg: e.message }
  } finally {
    testing.value = false
  }
}

async function save() {
  if (!editing.value.name) return message.warning('请填写名称')
  if (!editing.value.id && !editing.value.connectionString) return message.warning('请填写连接字符串')

  saving.value = true
  try {
    if (editing.value.id) {
      const body: any = {
        id: editing.value.id,
        name: editing.value.name,
        dbType: editing.value.dbType,
        // 留空表示不修改连接串，后端会保留原值
        connectionString: editing.value.connectionString || '',
        description: editing.value.description
      }
      await api.put(`/datasources/${editing.value.id}`, body)
      message.success('已更新')
    } else {
      await api.post('/datasources', {
        name: editing.value.name,
        dbType: editing.value.dbType,
        connectionString: editing.value.connectionString,
        description: editing.value.description
      })
      message.success('已创建')
    }
    showModal.value = false
    load()
  } catch (e: any) {
    message.error(e.message)
  } finally {
    saving.value = false
  }
}

async function remove(row: DataSourceItem) {
  try {
    await api.del(`/datasources/${row.id}`)
    message.success('已删除')
    load()
  } catch (e: any) {
    message.error(e.message)
  }
}

async function refreshMeta(row: DataSourceItem) {
  refreshing.value = row.id
  try {
    const r = await api.post<any>(`/datasources/${row.id}/refresh-metadata`)
    message.success(`元数据已刷新：${r.tableCount} 表 / ${r.columnCount} 字段`)
    load()
  } catch (e: any) {
    message.error(e.message)
  } finally {
    refreshing.value = null
  }
}

async function viewMeta(row: DataSourceItem) {
  metaDsName.value = row.name
  showMeta.value = true
  metaLoading.value = true
  meta.value = null
  metaTree.value = []
  metaTab.value = 'tables'
  try {
    const r = await api.get<MetadataTree>(`/datasources/${row.id}/metadata`)
    meta.value = r
    metaTree.value = r.tables.map((t) => ({
      key: `t-${t.name}`,
      label: `${t.name}  (${t.columns.length})`,
      children: t.columns.map((c) => ({
        key: `t-${t.name}-${c.name}`,
        label: `${c.name}  ${c.dataType || ''}${c.isPrimaryKey ? '  PK' : ''}${
          c.comment ? '  ·  ' + (c.comment.length > 28 ? c.comment.slice(0, 28) + '…' : c.comment) : ''
        }`
      }))
    }))
  } catch (e: any) {
    message.error(e.message)
  } finally {
    metaLoading.value = false
  }
}

function dbTypeLabel(v: number) {
  return DB_TYPES.find((d) => d.value === v)?.label || `未知(${v})`
}

const columns: DataTableColumns<DataSourceItem> = [
  { title: 'ID', key: 'id', width: 64 },
  {
    title: '名称',
    key: 'name',
    minWidth: 160,
    render: (row) =>
      h('div', { style: 'display:flex;align-items:center;gap:8px' }, [
        h(NIcon, { component: ServerOutline, size: 16, color: '#2F5CFF' }),
        h('span', { style: 'font-weight:550' }, row.name)
      ])
  },
  {
    title: '数据库类型',
    key: 'dbType',
    width: 140,
    render: (row) => h(NTag, { size: 'small', bordered: false, type: 'info' }, { default: () => dbTypeLabel(row.dbType) })
  },
  {
    title: '元数据',
    key: 'metadataCount',
    width: 110,
    render: (row) =>
      row.metadataCount > 0
        ? h(NTag, { size: 'small', bordered: false, type: 'success' }, { default: () => `${row.metadataCount} 字段` })
        : h(NText, { depth: 3, style: 'font-size:12px' }, { default: () => '未同步' })
  },
  { title: '描述', key: 'description', ellipsis: { tooltip: true }, minWidth: 140 },
  {
    title: '状态',
    key: 'isActive',
    width: 80,
    render: (row) => h(NTag, { size: 'small', type: row.isActive ? 'success' : 'default', bordered: false },
      { default: () => (row.isActive ? '启用' : '停用') })
  },
  {
    title: '操作',
    key: 'actions',
    width: 300,
    render: (row) =>
      h('div', { style: 'display:flex;gap:4px' }, [
        h(NTooltip, { trigger: 'hover' }, {
          trigger: () => h(NButton, { size: 'tiny', quaternary: true, onClick: () => viewMeta(row) },
            { icon: () => h(NIcon, { component: LayersOutline }) }),
          default: () => '查看元数据'
        }),
        h(NTooltip, { trigger: 'hover' }, {
          trigger: () => h(NButton, {
            size: 'tiny', quaternary: true, loading: refreshing.value === row.id,
            onClick: () => refreshMeta(row)
          }, { icon: () => h(NIcon, { component: SyncOutline }) }),
          default: () => '刷新元数据'
        }),
        h(NButton, { size: 'tiny', quaternary: true, onClick: () => openEdit(row) },
          { icon: () => h(NIcon, { component: CreateOutline }) }),
        h(NPopconfirm, { onPositiveClick: () => remove(row) }, {
          trigger: () => h(NButton, { size: 'tiny', quaternary: true, type: 'error' },
            { icon: () => h(NIcon, { component: TrashOutline }) }),
          default: () => '确认删除该数据源？'
        })
      ])
  }
]
</script>

<template>
  <div class="page-container">
    <div class="page-header">
      <div>
        <h2 class="page-title">数据源</h2>
        <div class="page-subtitle">连接业务数据库，同步表结构后即可编写报表 SQL</div>
      </div>
      <div class="flex-row">
        <n-input-group>
          <n-input v-model:value="keyword" placeholder="搜索名称" clearable style="width: 200px" @keyup.enter="load">
            <template #prefix><n-icon :component="SearchOutline" /></template>
          </n-input>
          <n-button @click="load"><template #icon><n-icon :component="SearchOutline" /></template></n-button>
        </n-input-group>
        <n-button @click="load"><template #icon><n-icon :component="RefreshOutline" /></template></n-button>
        <n-button type="primary" @click="openCreate">
          <template #icon><n-icon :component="AddOutline" /></template>
          新建数据源
        </n-button>
      </div>
    </div>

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
    />

    <!-- 新建/编辑 -->
    <n-modal v-model:show="showModal" preset="card" style="width: 620px" :bordered="false"
      :title="editing.id ? '编辑数据源' : '新建数据源'">
      <n-form label-placement="top">
        <n-form-item label="名称" required>
          <n-input v-model:value="editing.name" placeholder="例如：订单业务库" />
        </n-form-item>

        <n-form-item label="数据库类型" required>
          <n-select v-model:value="editing.dbType" :options="DB_TYPES" />
        </n-form-item>

        <n-form-item :label="editing.id ? '连接字符串（留空表示不修改）' : '连接字符串'" required>
          <n-input
            v-model:value="editing.connectionString"
            type="textarea"
            :rows="3"
            :placeholder="editing.id ? '留空则不修改原连接串' : connPlaceholder[editing.dbType]"
            class="mono"
          />
        </n-form-item>

        <n-form-item label="描述">
          <n-input v-model:value="editing.description" placeholder="可选" />
        </n-form-item>

        <div class="test-row">
          <n-button :loading="testing" @click="doTest">
            <template #icon><n-icon :component="FlashOutline" /></template>
            测试连接
          </n-button>
          <div v-if="testResult" class="test-result" :class="testResult.ok ? 'ok' : 'err'">
            {{ testResult.ok ? '✓' : '✕' }} {{ testResult.msg }}
          </div>
        </div>
      </n-form>

      <template #footer>
        <div style="display:flex;justify-content:flex-end;gap:10px">
          <n-button @click="showModal = false">取消</n-button>
          <n-button type="primary" :loading="saving" @click="save">保存</n-button>
        </div>
      </template>
    </n-modal>

    <!-- 元数据抽屉 -->
    <n-drawer v-model:show="showMeta" :width="480" placement="right">
      <n-drawer-content :title="`元数据 · ${metaDsName}`" closable>
        <n-spin :show="metaLoading">
          <div v-if="meta" class="meta-tabs">
            <button
              v-for="t in metaTabs"
              :key="t.key"
              class="meta-tab"
              :class="{ active: metaTab === t.key }"
              @click="metaTab = t.key"
            >
              {{ t.label }}
              <span class="meta-tab-count">{{ t.count }}</span>
            </button>
            <span class="meta-field-total">共 {{ meta.columnCount }} 个字段</span>
          </div>

          <template v-if="meta">
            <template v-if="metaTab === 'tables'">
              <n-tree
                v-if="metaTree.length"
                :data="metaTree"
                block-line
                :selectable="false"
                style="margin-top: 10px"
              />
              <n-empty v-else description="暂无表" style="margin-top: 48px" />
            </template>
            <template v-else>
              <div class="meta-hint">共 {{ currentNames.length }} 个{{ currentTabLabel }}</div>
              <div v-if="currentNames.length" class="meta-obj-list">
                <div v-for="n in currentNames" :key="n" class="meta-obj-item">{{ n }}</div>
              </div>
              <n-empty v-else :description="`暂无${currentTabLabel}`" style="margin-top: 48px" />
            </template>
          </template>
        </n-spin>
      </n-drawer-content>
    </n-drawer>
  </div>
</template>

<style scoped>
.test-row {
  display: flex;
  align-items: center;
  gap: 12px;
  margin-top: 4px;
}

.test-result {
  font-size: 12.5px;
  padding: 6px 10px;
  border-radius: 7px;
  max-width: 420px;
  overflow: hidden;
  text-overflow: ellipsis;
  white-space: nowrap;
}

.test-result.ok {
  background: rgba(18, 184, 134, 0.1);
  color: #12b886;
}

.test-result.err {
  background: rgba(250, 82, 82, 0.09);
  color: #fa5252;
}

.meta-tabs {
  display: flex;
  align-items: center;
  gap: 6px;
  flex-wrap: wrap;
  padding-bottom: 12px;
  border-bottom: 1px solid rgba(128, 140, 165, 0.14);
}

.meta-tab {
  display: inline-flex;
  align-items: center;
  gap: 6px;
  padding: 5px 12px;
  font-size: 12.5px;
  font-weight: 550;
  color: inherit;
  opacity: 0.68;
  background: rgba(128, 140, 165, 0.09);
  border: none;
  border-radius: 7px;
  cursor: pointer;
  transition: all 0.15s;
}

.meta-tab:hover {
  opacity: 0.92;
  background: rgba(128, 140, 165, 0.16);
}

.meta-tab.active {
  opacity: 1;
  color: #2f5cff;
  background: rgba(47, 92, 255, 0.1);
  box-shadow: inset 0 0 0 1px rgba(47, 92, 255, 0.28);
}

.meta-tab-count {
  min-width: 18px;
  padding: 0 5px;
  font-size: 11px;
  font-weight: 600;
  text-align: center;
  border-radius: 9px;
  background: rgba(128, 140, 165, 0.16);
}

.meta-tab.active .meta-tab-count {
  background: rgba(47, 92, 255, 0.14);
}

.meta-field-total {
  margin-left: auto;
  font-size: 11.5px;
  opacity: 0.45;
}

.meta-hint {
  margin: 10px 2px 2px;
  font-size: 11.5px;
  opacity: 0.45;
}

.meta-obj-list {
  display: flex;
  flex-direction: column;
  margin-top: 4px;
}

.meta-obj-item {
  padding: 7px 10px;
  font-size: 12.5px;
  font-family: 'JetBrains Mono', Consolas, monospace;
  border-radius: 7px;
}

.meta-obj-item:hover {
  background: rgba(128, 140, 165, 0.08);
}

.meta-chip b {
  color: #2f5cff;
  margin-left: 3px;
}
</style>
