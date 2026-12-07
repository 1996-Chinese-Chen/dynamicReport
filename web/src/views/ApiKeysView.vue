<script setup lang="ts">
import { ref, computed, onMounted, h } from 'vue'
import {
  NButton, NDataTable, NModal, NForm, NFormItem, NInput, NSelect, NSwitch,
  NTag, NPopconfirm, NDatePicker, useMessage, NEmpty, NAlert, NTooltip, NIcon, NInputNumber, NSpin
} from 'naive-ui'
import type { DataTableColumns } from 'naive-ui'
import { AddOutline, CopyOutline, TrashOutline, CreateOutline, KeyOutline } from '@vicons/ionicons5'
import { api, type PagedResponse } from '@/api'
import { useAuthStore } from '@/stores/auth'
import { useRouter } from 'vue-router'

interface ApiKeyItem {
  id: number
  name: string
  keyPrefix: string
  templateIds: number[]
  templateNames: string[]
  isActive: boolean
  expiresAt?: string | null
  lastUsedAt?: string | null
  createdAt: string
  rateLimitPerMinute?: number
  dailyQuota?: number
  ipWhitelist?: string | null
}

interface TemplateOption {
  label: string
  value: number
}

const message = useMessage()
const auth = useAuthStore()
const router = useRouter()
const origin = window.location.origin
const loading = ref(false)
const keys = ref<ApiKeyItem[]>([])

const showEditor = ref(false)
const editingId = ref<number | null>(null)
const saving = ref(false)
const form = ref({
  name: '',
  templateIds: [] as number[],
  isActive: true,
  expiresAt: null as number | null,
  rateLimitPerMinute: 60,
  dailyQuota: 10000,
  ipWhitelist: ''
})

// 用量统计
const showUsage = ref(false)
const usageLoading = ref(false)
const usageKeyName = ref('')
const usage = ref<any>(null)

async function openUsage(row: ApiKeyItem) {
  usageKeyName.value = row.name
  usage.value = null
  showUsage.value = true
  usageLoading.value = true
  try {
    usage.value = await api.get<any>(`/api-keys/${row.id}/usage`, { days: 7 })
  } catch (e: any) {
    message.error(e.message || '加载用量失败')
  } finally {
    usageLoading.value = false
  }
}

// 创建成功后只显示一次完整密钥
const showCreated = ref(false)
const createdKey = ref('')

const templateOptions = ref<TemplateOption[]>([])
const templateLoadError = ref('')

async function loadKeys() {
  loading.value = true
  try {
    keys.value = await api.get<ApiKeyItem[]>('/api-keys')
  } catch (e: any) {
    message.error(e.message || '加载密钥失败')
  } finally {
    loading.value = false
  }
}

async function loadTemplates() {
  templateLoadError.value = ''
  try {
    const res = await api.get<PagedResponse<{ id: number; name: string; code: string }>>('/templates', {
      pageIndex: 1,
      pageSize: 500
    })
    templateOptions.value = res.items.map((t) => ({ label: `${t.name}（${t.code}）`, value: t.id }))
  } catch (e: any) {
    templateLoadError.value = e.message || '模板加载失败'
    templateOptions.value = []
    message.error(templateLoadError.value)
  }
}

function openCreate() {
  editingId.value = null
  form.value = {
    name: '', templateIds: [], isActive: true, expiresAt: null,
    rateLimitPerMinute: 60, dailyQuota: 10000, ipWhitelist: ''
  }
  loadTemplates()
  showEditor.value = true
}

function openEdit(row: ApiKeyItem) {
  editingId.value = row.id
  form.value = {
    name: row.name,
    templateIds: [...row.templateIds],
    isActive: row.isActive,
    expiresAt: row.expiresAt ? new Date(row.expiresAt).getTime() : null,
    rateLimitPerMinute: row.rateLimitPerMinute ?? 60,
    dailyQuota: row.dailyQuota ?? 10000,
    ipWhitelist: row.ipWhitelist || ''
  }
  loadTemplates()
  showEditor.value = true
}

async function save() {
  if (!form.value.name.trim()) {
    message.warning('请填写密钥名称')
    return
  }
  saving.value = true
  try {
    const payload = {
      name: form.value.name.trim(),
      templateIds: form.value.templateIds,
      isActive: form.value.isActive,
      expiresAt: form.value.expiresAt ? new Date(form.value.expiresAt).toISOString() : null,
      rateLimitPerMinute: form.value.rateLimitPerMinute,
      dailyQuota: form.value.dailyQuota,
      ipWhitelist: form.value.ipWhitelist.trim() || null
    }
    if (editingId.value) {
      await api.put(`/api-keys/${editingId.value}`, payload)
      message.success('已保存')
    } else {
      const res = await api.post<{ id: number; key: string; keyPrefix: string }>('/api-keys', payload)
      createdKey.value = res.key
      showCreated.value = true
    }
    showEditor.value = false
    await loadKeys()
  } catch (e: any) {
    message.error(e.message || '保存失败')
  } finally {
    saving.value = false
  }
}

async function remove(row: ApiKeyItem) {
  try {
    await api.del(`/api-keys/${row.id}`)
    message.success('已删除')
    await loadKeys()
  } catch (e: any) {
    message.error(e.message || '删除失败')
  }
}

async function copy(text: string) {
  try {
    await navigator.clipboard.writeText(text)
    message.success('已复制到剪贴板')
  } catch {
    message.warning('复制失败，请手动选择文本复制')
  }
}

const columns = computed<DataTableColumns<ApiKeyItem>>(() => [
  { title: '名称', key: 'name', width: 150, ellipsis: { tooltip: true } },
  {
    title: '密钥前缀',
    key: 'keyPrefix',
    width: 150,
    render: (row) => h('code', { style: 'font-size:12px' }, row.keyPrefix + '…')
  },
  {
    title: '可调用模板',
    key: 'templateNames',
    render: (row) =>
      row.templateNames.length
        ? h('div', { style: 'display:flex;flex-wrap:wrap;gap:4px' },
            row.templateNames.map((n) => h(NTag, { size: 'small', type: 'info', bordered: false }, { default: () => n })))
        : h(NTag, { size: 'small', bordered: false }, { default: () => '全部模板' })
  },
  {
    title: '状态',
    key: 'isActive',
    width: 90,
    render: (row) =>
      h(NTag, { size: 'small', type: row.isActive ? 'success' : 'default', bordered: false },
        { default: () => (row.isActive ? '启用' : '禁用') })
  },
  {
    title: '过期时间',
    key: 'expiresAt',
    width: 165,
    render: (row) => (row.expiresAt ? new Date(row.expiresAt).toLocaleString('zh-CN') : '永不过期')
  },
  {
    title: '最后使用',
    key: 'lastUsedAt',
    width: 165,
    render: (row) => (row.lastUsedAt ? new Date(row.lastUsedAt).toLocaleString('zh-CN') : '未使用')
  },
  {
    title: '操作',
    key: 'actions',
    width: 210,
    render: (row) =>
      h('div', { style: 'display:flex;gap:6px' }, [
        h(NButton, { size: 'tiny', quaternary: true, onClick: () => openEdit(row) },
          { icon: () => h(NIcon, null, { default: () => h(CreateOutline) }), default: () => '编辑' }),
        h(NButton, { size: 'tiny', quaternary: true, onClick: () => openUsage(row) },
          { default: () => '用量' }),
        h(NPopconfirm, { onPositiveClick: () => remove(row) }, {
          trigger: () => h(NButton, { size: 'tiny', quaternary: true, type: 'error' },
            { icon: () => h(NIcon, null, { default: () => h(TrashOutline) }), default: () => '删除' }),
          default: () => `确定删除密钥「${row.name}」？删除后使用它的系统将无法再调用。`
        })
      ])
  }
])

onMounted(() => {
  loadKeys()
  loadTemplates()
})
</script>

<template>
  <div class="page">
    <div class="page-head">
      <div>
        <h2 class="page-title">API 密钥</h2>
        <p class="page-desc">
          给第三方系统生成调用密钥。密钥只能访问你勾选的报表模板，明文只在创建时显示一次。
        </p>
      </div>
      <div style="display: flex; gap: 8px">
        <n-button secondary @click="router.push('/api-key-test')">测试密钥</n-button>
        <n-button type="primary" @click="openCreate">
          <template #icon><n-icon><AddOutline /></n-icon></template>
          生成密钥
        </n-button>
      </div>
    </div>

    <n-alert type="info" :bordered="false" style="margin-bottom: 12px">
      调用方式：请求头加 <code>X-Api-Key: 你的密钥</code>。开放接口：
      <code>GET /api/open/templates</code>（可调用模板）、
      <code>POST /api/open/reports/{id}/preview</code>（预览数据）、
      <code>POST /api/open/reports/{id}/run</code>（生成报表，支持 JSON / 直接文件 / 下载链接）。
    </n-alert>

    <n-data-table
      :columns="columns"
      :data="keys"
      :loading="loading"
      :row-key="(row: ApiKeyItem) => row.id"
      size="small"
    >
      <template #empty>
        <n-empty description="还没有密钥，点右上角「生成密钥」创建一个" />
      </template>
    </n-data-table>

    <!-- 新建 / 编辑 -->
    <n-modal v-model:show="showEditor" preset="card" style="width: 560px" :title="editingId ? '编辑密钥' : '生成密钥'">
      <n-form label-placement="left" label-width="92">
        <n-form-item label="名称" required>
          <n-input v-model:value="form.name" placeholder="例如：教务系统对接" maxlength="100" />
        </n-form-item>
        <n-form-item label="可调用模板">
          <n-select
            v-model:value="form.templateIds"
            multiple
            filterable
            clearable
            :options="templateOptions"
            placeholder="不选表示可调用全部模板"
          >
            <template #empty>
              <div class="select-empty">
                {{ templateLoadError ? `加载失败：${templateLoadError}` : '当前租户下没有报表模板' }}
              </div>
            </template>
          </n-select>
        </n-form-item>
        <n-form-item v-if="!templateOptions.length" :show-label="false">
          <n-alert type="warning" :bordered="false" style="width: 100%">
            <template v-if="templateLoadError">
              模板加载失败：{{ templateLoadError }}
            </template>
            <template v-else>
              当前租户下没有可用的报表模板。如果你是平台超管，请先在顶部切换到有模板的租户；
              否则请先在「报表模板」页面创建模板，再回来生成密钥。
            </template>
          </n-alert>
        </n-form-item>
        <n-form-item label="过期时间">
          <n-date-picker v-model:value="form.expiresAt" type="datetime" clearable style="width: 100%" placeholder="不填表示永不过期" />
        </n-form-item>
        <n-form-item label="每分钟上限">
          <n-input-number v-model:value="form.rateLimitPerMinute" :min="1" :max="100000" style="width: 100%" />
        </n-form-item>
        <n-form-item label="每日上限">
          <n-input-number v-model:value="form.dailyQuota" :min="1" :max="100000000" style="width: 100%" />
        </n-form-item>
        <n-form-item label="IP 白名单">
          <n-input v-model:value="form.ipWhitelist" placeholder="不填不限制；多个用逗号分隔，支持 192.168.1.*" />
        </n-form-item>
        <n-form-item label="启用">
          <n-switch v-model:value="form.isActive" />
        </n-form-item>
      </n-form>
      <template #footer>
        <div style="display: flex; justify-content: flex-end; gap: 8px">
          <n-button @click="showEditor = false">取消</n-button>
          <n-button type="primary" :loading="saving" @click="save">保存</n-button>
        </div>
      </template>
    </n-modal>

    <!-- 调用用量 -->
    <n-modal v-model:show="showUsage" preset="card" style="width: 660px" :title="`调用用量：${usageKeyName}`">
      <n-spin :show="usageLoading">
        <template v-if="usage">
          <div class="usage-summary">
            <div class="usage-cell">
              <div class="usage-num">{{ usage.totalCalls }}</div>
              <div class="usage-label">近 7 天调用</div>
            </div>
            <div class="usage-cell">
              <div class="usage-num">{{ usage.successCalls }}</div>
              <div class="usage-label">成功</div>
            </div>
            <div class="usage-cell">
              <div class="usage-num">{{ usage.failedCalls }}</div>
              <div class="usage-label">失败</div>
            </div>
            <div class="usage-cell">
              <div class="usage-num">{{ usage.avgDurationMs }} ms</div>
              <div class="usage-label">平均耗时</div>
            </div>
          </div>
          <n-data-table
            size="small"
            :columns="[
              { title: '日期', key: 'date', width: 120 },
              { title: '调用次数', key: 'calls' },
              { title: '失败次数', key: 'failed' },
              { title: '平均耗时(ms)', key: 'avgDurationMs' }
            ]"
            :data="usage.days"
          />
        </template>
        <n-empty v-else-if="!usageLoading" description="暂无数据" />
      </n-spin>
    </n-modal>

    <!-- 创建成功：显示一次完整密钥 -->
    <n-modal v-model:show="showCreated" preset="card" style="width: 620px" title="密钥已生成">
      <n-alert type="warning" :bordered="false" style="margin-bottom: 12px">
        请立即复制保存，关闭后将无法再次查看完整密钥（只能看到前缀）。
      </n-alert>
      <n-input :value="createdKey" readonly type="textarea" :autosize="{ minRows: 2 }" />
      <div style="margin-top: 10px; display: flex; gap: 8px">
        <n-button type="primary" @click="copy(createdKey)">
          <template #icon><n-icon><CopyOutline /></n-icon></template>
          复制密钥
        </n-button>
        <n-button secondary @click="copy(`curl -H &quot;X-Api-Key: ${createdKey}&quot; ${origin}/api/open/templates`)">
          复制 curl 示例
        </n-button>
      </div>
      <div class="quick-example">
        <div class="quick-title">调用示例</div>
        <pre>$ curl -H "X-Api-Key: {{ createdKey }}" {{ origin }}/api/open/templates</pre>
        <pre>POST {{ origin }}/api/open/reports/15/run
{
  "parameters": { "startDate": "2026-01-01" },
  "format": "xlsx",
  "delivery": "url"
}</pre>
      </div>
      <template #footer>
        <div style="display: flex; justify-content: flex-end">
          <n-button type="primary" @click="showCreated = false">我已保存</n-button>
        </div>
      </template>
    </n-modal>
  </div>
</template>

<style scoped>
.usage-summary {
  display: grid;
  grid-template-columns: repeat(4, 1fr);
  gap: 10px;
  margin-bottom: 12px;
}

.usage-cell {
  padding: 10px 12px;
  border-radius: 6px;
  background: rgba(128, 140, 165, 0.08);
}

.usage-num {
  font-size: 20px;
  font-weight: 600;
}

.usage-label {
  font-size: 12px;
  opacity: 0.6;
  margin-top: 2px;
}

.page {
  padding: 16px;
}

.page-head {
  display: flex;
  align-items: flex-start;
  justify-content: space-between;
  gap: 16px;
  margin-bottom: 12px;
}

.page-title {
  margin: 0;
  font-size: 18px;
  font-weight: 600;
}

.page-desc {
  margin: 4px 0 0;
  font-size: 12.5px;
  opacity: 0.65;
}

.quick-example {
  margin-top: 14px;
  padding: 10px 12px;
  border-radius: 6px;
  background: rgba(128, 140, 165, 0.08);
}

.quick-title {
  font-size: 12.5px;
  opacity: 0.7;
  margin-bottom: 6px;
}

.quick-example pre {
  margin: 6px 0 0;
  font-size: 12px;
  white-space: pre-wrap;
  word-break: break-all;
}

.select-empty {
  padding: 8px 12px;
  font-size: 12.5px;
  opacity: 0.7;
}
</style>
