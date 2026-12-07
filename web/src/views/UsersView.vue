<script setup lang="ts">
import { ref, computed, onMounted, h } from 'vue'
import {
  NButton, NIcon, NDataTable, NModal, NForm, NFormItem, NInput, NSelect,
  NTag, NSwitch, NPopconfirm, useMessage, NEmpty, NAlert, NTooltip
} from 'naive-ui'
import type { DataTableColumns } from 'naive-ui'
import { AddOutline, KeyOutline, RefreshOutline, ShieldCheckmarkOutline } from '@vicons/ionicons5'
import { api } from '@/api'
import { useAuthStore } from '@/stores/auth'

interface UserRow {
  id: number
  username: string
  email: string
  displayName?: string
  role: string
  isActive: boolean
  lastLoginAt?: string
  createdAt: string
  tenantId?: number
  tenantName?: string
}

const message = useMessage()
const auth = useAuthStore()

const loading = ref(false)
const list = ref<UserRow[]>([])
const tenantOptions = ref<{ label: string; value: number }[]>([])

const showModal = ref(false)
const saving = ref(false)
const editing = ref<any>({
  id: null, username: '', email: '', password: '', displayName: '',
  role: 'User', isActive: true, tenantId: null as number | null
})

const showPwdModal = ref(false)
const pwdUser = ref<UserRow | null>(null)
const newPassword = ref('')
const savingPwd = ref(false)

const roleOptions = [
  { label: '租户管理员', value: 'TenantAdmin', desc: '可管理本租户下的成员、数据源、模板' },
  { label: '普通用户', value: 'User', desc: '可创建/编辑模板并运行报表' },
  { label: '只读用户', value: 'Viewer', desc: '仅可运行报表与导出' }
]

if (auth.isSuperAdmin) {
  roleOptions.unshift({ label: '平台超级管理员', value: 'SuperAdmin', desc: '跨租户的全局管理权限' })
}

const ROLE_LABEL: Record<string, string> = {
  SuperAdmin: '超级管理员',
  TenantAdmin: '租户管理员',
  User: '普通用户',
  Viewer: '只读用户'
}

async function load() {
  loading.value = true
  try {
    list.value = await api.get<UserRow[]>('/users')
  } catch (e: any) {
    message.error(e.message)
  } finally {
    loading.value = false
  }
}

/** 平台超管：加载租户列表用于绑定成员所属租户 */
async function loadTenants() {
  if (!auth.isSuperAdmin) return
  try {
    const r = await api.get<any>('/tenants', { pageIndex: 1, pageSize: 200 })
    tenantOptions.value = (r.items || [])
      .filter((t: any) => t.isActive)
      .map((t: any) => ({ label: `${t.name} (${t.code})`, value: t.id }))
  } catch {
    /* 忽略 */
  }
}

onMounted(() => {
  loadTenants()
  load()
})

function openCreate() {
  editing.value = {
    id: null, username: '', email: '', password: '', displayName: '',
    role: 'User', isActive: true, tenantId: auth.tenantId ?? null
  }
  showModal.value = true
}

function openEdit(row: UserRow) {
  editing.value = {
    id: row.id, username: row.username, email: row.email, password: '',
    displayName: row.displayName || '', role: row.role, isActive: row.isActive,
    tenantId: row.tenantId ?? null
  }
  showModal.value = true
}

async function save() {
  const e = editing.value
  if (!e.username.trim()) return message.warning('请填写用户名')
  if (!e.email.trim()) return message.warning('请填写邮箱')
  if (!e.id && (!e.password || e.password.length < 6)) return message.warning('初始密码至少 6 位')
  if (auth.isSuperAdmin && e.role !== 'SuperAdmin' && !e.tenantId)
    return message.warning('请选择该成员所属的租户')
  saving.value = true
  try {
    await api.post('/users', {
      id: e.id,
      username: e.username,
      email: e.email,
      password: e.password || null,
      displayName: e.displayName || null,
      role: e.role,
      isActive: e.isActive,
      tenantId: e.role === 'SuperAdmin' ? null : e.tenantId
    })
    message.success('已保存')
    showModal.value = false
    load()
  } catch (err: any) {
    message.error(err.message)
  } finally {
    saving.value = false
  }
}

function openPwd(row: UserRow) {
  pwdUser.value = row
  newPassword.value = ''
  showPwdModal.value = true
}

async function resetPwd() {
  if (!newPassword.value || newPassword.value.length < 6) return message.warning('密码至少 6 位')
  savingPwd.value = true
  try {
    await api.post(`/users/${pwdUser.value!.id}/reset-password`, { newPassword: newPassword.value })
    message.success('密码已重置')
    showPwdModal.value = false
  } catch (e: any) {
    message.error(e.message)
  } finally {
    savingPwd.value = false
  }
}

async function remove(row: UserRow) {
  try {
    await api.del(`/users/${row.id}`)
    message.success('已删除')
    load()
  } catch (e: any) {
    message.error(e.message)
  }
}

function fmt(s?: string) {
  if (!s) return '从未登录'
  const d = new Date(s)
  return `${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, '0')}-${String(d.getDate()).padStart(2, '0')} ${String(d.getHours()).padStart(2, '0')}:${String(d.getMinutes()).padStart(2, '0')}`
}

const roleTagType = (role: string) =>
  role === 'SuperAdmin' ? 'error' : role === 'TenantAdmin' ? 'info' : role === 'User' ? 'success' : 'default'

const columns = computed<DataTableColumns<UserRow>>(() => {
  const cols: DataTableColumns<UserRow> = [
  {
    title: '成员',
    key: 'username',
    minWidth: 220,
    render: (row) => h('div', { class: 'user-cell' }, [
      h('div', { class: 'user-avatar' }, (row.displayName || row.username).slice(0, 1).toUpperCase()),
      h('div', null, [
        h('div', { class: 'user-name' }, [
          row.displayName || row.username,
          row.id === auth.user?.id ? h(NTag, { size: 'tiny', bordered: false, type: 'info', style: 'margin-left:6px' }, { default: () => '我' }) : null
        ]),
        h('div', { class: 'user-mail' }, row.email)
      ])
    ])
  },
  {
    title: '角色',
    key: 'role',
    width: 130,
    render: (row) => h(NTag, { size: 'small', bordered: false, type: roleTagType(row.role) },
      { default: () => ROLE_LABEL[row.role] || row.role })
  },
  {
    title: '状态',
    key: 'isActive',
    width: 90,
    render: (row) => h(NTag, { size: 'small', bordered: false, type: row.isActive ? 'success' : 'default' },
      { default: () => (row.isActive ? '启用' : '停用') })
  },
  {
    title: '最近登录',
    key: 'lastLoginAt',
    width: 170,
    render: (row) => h('span', { class: 'muted' }, fmt(row.lastLoginAt))
  },
  {
    title: '操作',
    key: 'actions',
    width: 220,
    render: (row) => h('div', { style: 'display:flex;gap:6px' }, [
      h(NButton, { size: 'tiny', onClick: () => openEdit(row) }, { default: () => '编辑' }),
      h(NTooltip, null, {
        trigger: () => h(NButton, { size: 'tiny', quaternary: true, onClick: () => openPwd(row) },
          { icon: () => h(NIcon, { component: KeyOutline }) }),
        default: () => '重置密码'
      }),
      h(NPopconfirm, { onPositiveClick: () => remove(row) }, {
        trigger: () => h(NButton, {
          size: 'tiny', type: 'error', quaternary: true,
          disabled: row.id === auth.user?.id
        }, { default: () => '删除' }),
        default: () => `确认删除成员「${row.username}」？`
      })
    ])
  }
  ]

  // 平台超管需要看到成员归属的租户
  if (auth.isSuperAdmin) {
    cols.splice(2, 0, {
      title: '所属租户',
      key: 'tenantName',
      width: 160,
      render: (row: UserRow) => h('span', { class: 'muted' },
        row.role === 'SuperAdmin' ? '平台级（无租户）' : (row.tenantName || (row.tenantId ? `#${row.tenantId}` : '—')))
    })
  }
  return cols
})
</script>

<template>
  <div class="page-container">
    <div class="page-header">
      <div>
        <h2 class="page-title">成员管理</h2>
        <div class="page-subtitle">
          {{ auth.isSuperAdmin
            ? '平台视角：右上角切换租户可查看该租户成员，新增成员时需指定所属租户'
            : '管理当前租户下的用户与角色权限' }}
        </div>
      </div>
      <div class="flex-row">
        <n-button @click="load">
          <template #icon><n-icon :component="RefreshOutline" /></template>
          刷新
        </n-button>
        <n-button type="primary" @click="openCreate">
          <template #icon><n-icon :component="AddOutline" /></template>
          新增成员
        </n-button>
      </div>
    </div>

    <n-alert type="default" :bordered="false" style="margin-bottom: 16px">
      <template #icon><n-icon :component="ShieldCheckmarkOutline" /></template>
      角色权限：<b>租户管理员</b> 可管理成员/数据源/模板；<b>普通用户</b> 可建模板运行报表；<b>只读用户</b> 仅运行与导出。
    </n-alert>

    <n-data-table
      :columns="columns"
      :data="list"
      :loading="loading"
      :bordered="false"
      :single-line="false"
      :row-key="(r: UserRow) => r.id"
      class="card-table"
    >
      <template #empty>
        <n-empty description="暂无成员" style="padding: 50px 0" />
      </template>
    </n-data-table>

    <n-modal v-model:show="showModal" preset="card" style="width: 580px" :bordered="false"
      :title="editing.id ? '编辑成员' : '新增成员'">
      <n-form label-placement="top">
        <div class="form-grid">
          <n-form-item label="用户名" required>
            <n-input v-model:value="editing.username" placeholder="登录账号" />
          </n-form-item>
          <n-form-item label="显示名称">
            <n-input v-model:value="editing.displayName" placeholder="可选" />
          </n-form-item>
        </div>

        <n-form-item label="邮箱" required>
          <n-input v-model:value="editing.email" placeholder="user@example.com" />
        </n-form-item>

        <n-form-item v-if="auth.isSuperAdmin && editing.role !== 'SuperAdmin'" label="所属租户" required>
          <n-select
            v-model:value="editing.tenantId"
            :options="tenantOptions"
            filterable
            placeholder="选择该成员归属的租户"
          />
        </n-form-item>

        <n-form-item :label="editing.id ? '重置密码（留空不修改）' : '初始密码'" :required="!editing.id">
          <n-input v-model:value="editing.password" type="password" show-password-on="click"
            placeholder="至少 6 位" />
        </n-form-item>

        <n-form-item label="角色" required>
          <n-select v-model:value="editing.role" :options="roleOptions" />
        </n-form-item>

        <n-form-item label="启用账号">
          <n-switch v-model:value="editing.isActive" />
        </n-form-item>
      </n-form>

      <template #footer>
        <div style="display:flex;justify-content:flex-end;gap:10px">
          <n-button @click="showModal = false">取消</n-button>
          <n-button type="primary" :loading="saving" @click="save">保存</n-button>
        </div>
      </template>
    </n-modal>

    <n-modal v-model:show="showPwdModal" preset="card" style="width: 420px" :bordered="false"
      :title="`重置密码 · ${pwdUser?.username || ''}`">
      <n-form label-placement="top">
        <n-form-item label="新密码" required>
          <n-input v-model:value="newPassword" type="password" show-password-on="click"
            placeholder="至少 6 位" @keyup.enter="resetPwd" />
        </n-form-item>
      </n-form>
      <template #footer>
        <div style="display:flex;justify-content:flex-end;gap:10px">
          <n-button @click="showPwdModal = false">取消</n-button>
          <n-button type="primary" :loading="savingPwd" @click="resetPwd">确认重置</n-button>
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

:deep(.user-cell) {
  display: flex;
  align-items: center;
  gap: 10px;
}

:deep(.user-avatar) {
  width: 32px;
  height: 32px;
  flex: none;
  border-radius: 50%;
  background: linear-gradient(135deg, #2f5cff, #7d4bff);
  color: #fff;
  font-size: 12.5px;
  font-weight: 700;
  display: flex;
  align-items: center;
  justify-content: center;
}

:deep(.user-name) {
  font-weight: 570;
  font-size: 13.5px;
  display: flex;
  align-items: center;
}

:deep(.user-mail) {
  font-size: 11.5px;
  opacity: 0.45;
  margin-top: 1px;
}

:deep(.muted) {
  font-size: 12px;
  opacity: 0.55;
}

.form-grid {
  display: grid;
  grid-template-columns: 1fr 1fr;
  gap: 0 16px;
}
</style>
