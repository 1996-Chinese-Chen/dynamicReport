<script setup lang="ts">
import { ref, onMounted, h, computed } from 'vue'
import {
  NButton, NIcon, NDataTable, NInput, NModal, NForm, NFormItem, NInputNumber,
  NTag, NPopconfirm, useMessage, NEmpty, NText, NPagination
} from 'naive-ui'
import type { DataTableColumns } from 'naive-ui'
import { AddOutline, SearchOutline, RefreshOutline, BusinessOutline } from '@vicons/ionicons5'
import { api, type PagedResponse } from '@/api'

interface TenantRow {
  id: number
  code: string
  name: string
  isActive: boolean
  userCount: number
  dataSourceCount: number
  templateCount: number
  createdAt: string
}

const message = useMessage()
const loading = ref(false)
const list = ref<TenantRow[]>([])
const total = ref(0)
const pageIndex = ref(1)
const pageSize = ref(20)
const keyword = ref('')

const showModal = ref(false)
const saving = ref(false)
const editing = ref<any>({
  id: null, code: '', name: '', description: '', contactEmail: '', contactPhone: '',
  maxUsers: 100, maxDatasources: 20, adminEmail: '', adminPassword: ''
})

async function load() {
  loading.value = true
  try {
    const res = await api.get<PagedResponse<TenantRow>>('/tenants', {
      pageIndex: pageIndex.value,
      pageSize: pageSize.value,
      keyword: keyword.value || undefined
    })
    list.value = res.items
    total.value = res.total
  } catch (e: any) {
    message.error(e.message)
  } finally {
    loading.value = false
  }
}

onMounted(load)

function search() {
  pageIndex.value = 1
  load()
}

function openCreate() {
  editing.value = {
    id: null, code: '', name: '', description: '', contactEmail: '', contactPhone: '',
    maxUsers: 100, maxDatasources: 20, adminEmail: '', adminPassword: ''
  }
  showModal.value = true
}

async function save() {
  const e = editing.value
  if (!e.code.trim()) return message.warning('请填写租户编码')
  if (!e.name.trim()) return message.warning('请填写租户名称')
  if (!e.id) {
    if (!e.adminEmail.trim()) return message.warning('请填写管理员邮箱')
    if (!e.adminPassword || e.adminPassword.length < 6) return message.warning('管理员初始密码至少 6 位')
  }
  saving.value = true
  try {
    if (e.id) {
      await api.put(`/tenants/${e.id}`, {
        name: e.name, description: e.description || null,
        contactEmail: e.contactEmail || null, contactPhone: e.contactPhone || null,
        maxUsers: e.maxUsers, maxDatasources: e.maxDatasources
      })
    } else {
      await api.post('/tenants', {
        code: e.code, name: e.name, description: e.description || null,
        contactEmail: e.contactEmail || null, contactPhone: e.contactPhone || null,
        maxUsers: e.maxUsers, maxDatasources: e.maxDatasources,
        adminEmail: e.adminEmail, adminPassword: e.adminPassword
      })
    }
    message.success('已保存')
    showModal.value = false
    load()
  } catch (err: any) {
    message.error(err.message)
  } finally {
    saving.value = false
  }
}

async function toggle(row: TenantRow) {
  try {
    await api.post(`/tenants/${row.id}/toggle`)
    message.success(row.isActive ? '已停用' : '已启用')
    load()
  } catch (e: any) {
    message.error(e.message)
  }
}

function fmtDate(s: string) {
  if (!s) return '—'
  const d = new Date(s)
  return `${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, '0')}-${String(d.getDate()).padStart(2, '0')}`
}

const columns = computed<DataTableColumns<TenantRow>>(() => [
  {
    title: '租户',
    key: 'name',
    minWidth: 200,
    render: (row) => h('div', { class: 'tenant-cell' }, [
      h('div', { class: 'tenant-mark' }, h(NIcon, { size: 15 }, { default: () => h(BusinessOutline) })),
      h('div', null, [
        h('div', { class: 'tenant-name' }, row.name),
        h('div', { class: 'tenant-code' }, row.code)
      ])
    ])
  },
  {
    title: '状态',
    key: 'isActive',
    width: 100,
    render: (row) => h(NTag, {
      size: 'small', bordered: false, type: row.isActive ? 'success' : 'default'
    }, { default: () => (row.isActive ? '启用' : '停用') })
  },
  { title: '成员', key: 'userCount', width: 90, align: 'center' },
  { title: '数据源', key: 'dataSourceCount', width: 90, align: 'center' },
  { title: '模板', key: 'templateCount', width: 90, align: 'center' },
  {
    title: '创建时间',
    key: 'createdAt',
    width: 130,
    render: (row) => h(NText, { depth: 3 }, { default: () => fmtDate(row.createdAt) })
  },
  {
    title: '操作',
    key: 'actions',
    width: 160,
    render: (row) => h('div', { style: 'display:flex;gap:6px' }, [
      h(NButton, {
        size: 'tiny',
        onClick: () => {
          editing.value = {
            id: row.id, code: row.code, name: row.name, description: '',
            contactEmail: '', contactPhone: '', maxUsers: 100, maxDatasources: 20,
            adminEmail: '', adminPassword: ''
          }
          showModal.value = true
        }
      }, { default: () => '编辑' }),
      h(NPopconfirm, {
        onPositiveClick: () => toggle(row)
      }, {
        trigger: () => h(NButton, { size: 'tiny', type: row.isActive ? 'warning' : 'success', quaternary: true },
          { default: () => (row.isActive ? '停用' : '启用') }),
        default: () => (row.isActive ? '停用后该租户所有用户将无法登录，确认？' : '确认启用该租户？')
      })
    ])
  }
])
</script>

<template>
  <div class="page-container">
    <div class="page-header">
      <div>
        <h2 class="page-title">租户管理</h2>
        <div class="page-subtitle">平台级多租户，数据按 tenant_id 行级隔离</div>
      </div>
      <div class="flex-row">
        <n-input v-model:value="keyword" placeholder="搜索名称 / 编码" clearable style="width: 220px"
          @keyup.enter="search">
          <template #prefix><n-icon :component="SearchOutline" /></template>
        </n-input>
        <n-button @click="search">
          <template #icon><n-icon :component="RefreshOutline" /></template>
          查询
        </n-button>
        <n-button type="primary" @click="openCreate">
          <template #icon><n-icon :component="AddOutline" /></template>
          新建租户
        </n-button>
      </div>
    </div>

    <n-data-table
      :columns="columns"
      :data="list"
      :loading="loading"
      :bordered="false"
      :single-line="false"
      :row-key="(r: TenantRow) => r.id"
      class="card-table"
    >
      <template #empty>
        <n-empty description="暂无租户" style="padding: 50px 0" />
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

    <n-modal v-model:show="showModal" preset="card" style="width: 640px" :bordered="false"
      :title="editing.id ? '编辑租户' : '新建租户'">
      <n-form label-placement="top">
        <div class="form-grid">
          <n-form-item label="租户编码" required>
            <n-input v-model:value="editing.code" :disabled="!!editing.id" placeholder="例如 ACME（大写字母）" />
          </n-form-item>
          <n-form-item label="租户名称" required>
            <n-input v-model:value="editing.name" placeholder="例如 示例科技有限公司" />
          </n-form-item>
        </div>

        <n-form-item label="描述">
          <n-input v-model:value="editing.description" type="textarea" :rows="2" placeholder="可选" />
        </n-form-item>

        <div class="form-grid">
          <n-form-item label="联系邮箱">
            <n-input v-model:value="editing.contactEmail" placeholder="可选" />
          </n-form-item>
          <n-form-item label="联系电话">
            <n-input v-model:value="editing.contactPhone" placeholder="可选" />
          </n-form-item>
        </div>

        <div class="form-grid">
          <n-form-item label="最大成员数">
            <n-input-number v-model:value="editing.maxUsers" :min="1" :max="10000" style="width: 100%" />
          </n-form-item>
          <n-form-item label="最大数据源数">
            <n-input-number v-model:value="editing.maxDatasources" :min="1" :max="1000" style="width: 100%" />
          </n-form-item>
        </div>

        <template v-if="!editing.id">
          <div class="divider-title">租户管理员账号</div>
          <n-alert type="info" :bordered="false" style="margin-bottom: 12px">
            创建租户会同时创建该租户的管理员账号，它自动归属到本租户；后续成员可在「成员管理」中添加，
            平台管理员也能在「成员管理」为成员指定所属租户。
          </n-alert>
          <div class="form-grid">
            <n-form-item label="管理员登录邮箱" required>
              <n-input v-model:value="editing.adminEmail" placeholder="admin@acme.com" />
            </n-form-item>
            <n-form-item label="初始密码" required>
              <n-input v-model:value="editing.adminPassword" type="password" show-password-on="click"
                placeholder="至少 6 位" />
            </n-form-item>
          </div>
        </template>
      </n-form>

      <template #footer>
        <div style="display:flex;justify-content:flex-end;gap:10px">
          <n-button @click="showModal = false">取消</n-button>
          <n-button type="primary" :loading="saving" @click="save">保存</n-button>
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

:deep(.tenant-cell) {
  display: flex;
  align-items: center;
  gap: 10px;
}

:deep(.tenant-mark) {
  width: 30px;
  height: 30px;
  flex: none;
  border-radius: 8px;
  background: rgba(47, 92, 255, 0.1);
  color: #2f5cff;
  display: flex;
  align-items: center;
  justify-content: center;
}

:deep(.tenant-name) {
  font-weight: 570;
  font-size: 13.5px;
}

:deep(.tenant-code) {
  font-size: 11.5px;
  opacity: 0.45;
  margin-top: 1px;
  letter-spacing: 0.03em;
}

.form-grid {
  display: grid;
  grid-template-columns: 1fr 1fr;
  gap: 0 16px;
}

.divider-title {
  font-size: 12.5px;
  font-weight: 600;
  opacity: 0.55;
  margin: 6px 0 12px;
  padding-top: 10px;
  border-top: 1px dashed rgba(128, 140, 165, 0.22);
}

.pager {
  display: flex;
  justify-content: flex-end;
  margin-top: 16px;
}
</style>
