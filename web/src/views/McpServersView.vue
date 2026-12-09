<script setup lang="ts">
import { ref, onMounted, h, computed } from 'vue'
import {
  NButton, NIcon, NCard, NGrid, NGi, NTag, NModal, NForm, NFormItem, NInput,
  NSelect, NSwitch, NPopconfirm, useMessage, NEmpty, NAlert, NCode, NTooltip,
  NDivider, NSpin
} from 'naive-ui'
import {
  AddOutline, CreateOutline, TrashOutline, CopyOutline, GitNetworkOutline,
  CubeOutline, TerminalOutline, CheckmarkOutline
} from '@vicons/ionicons5'
import { api, type McpServerItem } from '@/api'

const message = useMessage()

const loading = ref(false)
const list = ref<McpServerItem[]>([])

const showModal = ref(false)
const saving = ref(false)
const editing = ref<any>({
  id: null, name: '', transport: 'sse', endpointUrl: '', authHeader: '',
  authToken: '', description: '', isActive: true, hasAuthToken: false
})

const builtinEndpoint = computed(() => `${location.origin}/mcp`)

const toolList = [
  { name: 'list_datasources', desc: '列出当前租户的全部数据源' },
  { name: 'get_metadata', desc: '读取指定数据源的表/字段元数据' },
  { name: 'execute_sql_preview', desc: '预览执行 SELECT 语句（最多 N 行）' },
  { name: 'list_templates', desc: '按关键字检索报表模板' },
  { name: 'get_template_detail', desc: '获取模板 SQL 与参数定义' },
  { name: 'create_template', desc: '创建新的报表模板' },
  { name: 'update_template', desc: '更新模板 SQL / 名称 / 分类' },
  { name: 'test_datasource', desc: '测试数据源连通性' }
]

const claudeConfig = computed(() => JSON.stringify({
  mcpServers: {
    'dynamic-report': {
      type: 'http',
      url: builtinEndpoint.value,
      headers: { 'X-Api-Key': 'dr_xxxxxxxx' }
    }
  }
}, null, 2))

const cursorConfig = computed(() => JSON.stringify({
  mcpServers: {
    'dynamic-report': {
      url: builtinEndpoint.value,
      headers: { 'X-Api-Key': 'dr_xxxxxxxx' }
    }
  }
}, null, 2))

async function copy(text: string) {
  try {
    await navigator.clipboard.writeText(text)
    message.success('已复制到剪贴板')
  } catch {
    message.warning('复制失败，请手动选择复制')
  }
}

async function load() {
  loading.value = true
  try {
    list.value = await api.get<McpServerItem[]>('/mcp-servers')
  } catch (e: any) {
    message.error(e.message)
  } finally {
    loading.value = false
  }
}

onMounted(load)

function openCreate() {
  editing.value = {
    id: null, name: '', transport: 'sse', endpointUrl: '', authHeader: '',
    authToken: '', description: '', isActive: true, hasAuthToken: false
  }
  showModal.value = true
}

function openEdit(row: McpServerItem) {
  editing.value = {
    id: row.id, name: row.name, transport: row.transport,
    endpointUrl: row.endpointUrl || '', authHeader: '', authToken: '',
    description: row.description || '', isActive: row.isActive, hasAuthToken: row.hasAuth
  }
  api.get<any>(`/mcp-servers/${row.id}`).then((d) => {
    editing.value.authHeader = d.authHeader || ''
  }).catch(() => {})
  showModal.value = true
}

async function save() {
  const e = editing.value
  if (!e.name.trim()) return message.warning('请填写名称')
  if (!e.endpointUrl.trim()) return message.warning('请填写 Endpoint URL')
  saving.value = true
  try {
    await api.post('/mcp-servers', {
      id: e.id,
      name: e.name,
      transport: e.transport,
      endpointUrl: e.endpointUrl,
      authHeader: e.authHeader || null,
      authToken: e.authToken || null,
      description: e.description || null,
      isActive: e.isActive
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

async function remove(row: McpServerItem) {
  try {
    await api.del(`/mcp-servers/${row.id}`)
    message.success('已删除')
    load()
  } catch (e: any) {
    message.error(e.message)
  }
}

function transportLabel(t: string) {
  return t === 'sse' ? 'SSE' : t === 'http' ? 'Streamable HTTP' : t.toUpperCase()
}
</script>

<template>
  <div class="page-container">
    <div class="page-header">
      <div>
        <h2 class="page-title">MCP 集成</h2>
        <div class="page-subtitle">平台内置 MCP Server，同时支持接入外部 MCP 服务器</div>
      </div>
      <n-button type="primary" @click="openCreate">
        <template #icon><n-icon :component="AddOutline" /></template>
        新增外部 MCP
      </n-button>
    </div>

    <!-- 内置 MCP -->
    <n-card :bordered="false" class="builtin-card">
      <div class="builtin-head">
        <div class="builtin-icon">
          <n-icon :component="CubeOutline" :size="22" />
        </div>
        <div class="builtin-title-wrap">
          <div class="builtin-title">
            内置 MCP Server
            <n-tag size="tiny" type="success" :bordered="false">运行中</n-tag>
          </div>
          <div class="builtin-sub">基于官方 ModelContextProtocol.AspNetCore SDK，通过 HTTP 传输暴露报表能力</div>
        </div>
        <n-button size="small" secondary @click="copy(builtinEndpoint)">
          <template #icon><n-icon :component="CopyOutline" /></template>
          复制地址
        </n-button>
      </div>

      <div class="endpoint-box">
        <span class="endpoint-label">Endpoint</span>
        <code class="endpoint-url">{{ builtinEndpoint }}</code>
        <n-tag size="tiny" :bordered="false" type="info">Streamable HTTP · Stateless</n-tag>
      </div>

      <div class="tool-section">
        <div class="section-label">
          <n-icon :component="TerminalOutline" />
          可用工具（{{ toolList.length }}）
        </div>
        <div class="tool-grid">
          <div v-for="t in toolList" :key="t.name" class="tool-item">
            <div class="tool-name">
              <n-icon :component="CheckmarkOutline" :size="13" />
              {{ t.name }}
            </div>
            <div class="tool-desc">{{ t.desc }}</div>
          </div>
        </div>
      </div>

      <n-divider style="margin: 18px 0 14px" />

      <div class="section-label" style="margin-bottom: 10px">
        <n-icon :component="GitNetworkOutline" />
        客户端接入配置
      </div>
      <n-alert type="info" :bordered="false" style="margin-bottom: 12px">
        把下面配置粘贴到客户端的 MCP 配置文件中，并将 <code>dr_xxxxxxxx</code> 替换为「API 密钥」页面创建的租户密钥。
        工具调用会以该密钥所属租户与模板范围执行，自动隔离数据；只支持 API Key，不再接受登录 JWT。
      </n-alert>

      <n-grid :cols="24" :x-gap="16" :y-gap="16" responsive="screen" item-responsive>
        <n-gi :span="24" :m="12">
          <div class="cfg-head">
            <span>Claude Desktop / Claude Code</span>
            <n-button size="tiny" quaternary @click="copy(claudeConfig)">
              <template #icon><n-icon :component="CopyOutline" /></template>
              复制
            </n-button>
          </div>
          <n-code :code="claudeConfig" language="json" word-wrap class="cfg-code" />
        </n-gi>
        <n-gi :span="24" :m="12">
          <div class="cfg-head">
            <span>Cursor / 其他 MCP 客户端</span>
            <n-button size="tiny" quaternary @click="copy(cursorConfig)">
              <template #icon><n-icon :component="CopyOutline" /></template>
              复制
            </n-button>
          </div>
          <n-code :code="cursorConfig" language="json" word-wrap class="cfg-code" />
        </n-gi>
      </n-grid>
    </n-card>

    <!-- 外部 MCP -->
    <div class="ext-head">
      <div>
        <h3 class="ext-title">外部 MCP 服务器</h3>
        <div class="ext-sub">配置第三方 MCP 服务，供 AI 生成报表时扩展能力</div>
      </div>
    </div>

    <n-spin :show="loading">
      <n-grid :cols="24" :x-gap="16" :y-gap="16" responsive="screen" item-responsive>
        <n-gi v-for="s in list" :key="s.id" :span="24" :m="12" :l="8">
          <n-card :bordered="false" class="mcp-card">
            <div class="mcp-head">
              <div class="mcp-icon">
                <n-icon :component="GitNetworkOutline" :size="18" />
              </div>
              <div class="mcp-title-wrap">
                <div class="mcp-title">{{ s.name }}</div>
                <div class="mcp-sub">{{ transportLabel(s.transport) }}</div>
              </div>
              <n-tag size="tiny" :bordered="false" :type="s.isActive ? 'success' : 'default'">
                {{ s.isActive ? '启用' : '停用' }}
              </n-tag>
            </div>

            <div class="mcp-meta">
              <div class="meta-line">
                <span class="meta-key">Endpoint</span>
                <span class="meta-val mono">{{ s.endpointUrl || '—' }}</span>
              </div>
              <div class="meta-line">
                <span class="meta-key">鉴权</span>
                <span class="meta-val">
                  <n-tag size="tiny" :bordered="false" :type="s.hasAuth ? 'success' : 'default'">
                    {{ s.hasAuth ? '已配置 Token' : '无鉴权' }}
                  </n-tag>
                </span>
              </div>
              <div v-if="s.description" class="meta-line">
                <span class="meta-key">说明</span>
                <span class="meta-val">{{ s.description }}</span>
              </div>
            </div>

            <div class="mcp-actions">
              <n-button size="tiny" @click="openEdit(s)">
                <template #icon><n-icon :component="CreateOutline" /></template>
                编辑
              </n-button>
              <n-popconfirm @positive-click="remove(s)">
                <template #trigger>
                  <n-button size="tiny" type="error" quaternary>
                    <template #icon><n-icon :component="TrashOutline" /></template>
                  </n-button>
                </template>
                确认删除该 MCP 服务器？
              </n-popconfirm>
            </div>
          </n-card>
        </n-gi>

        <n-gi v-if="!list.length && !loading" :span="24">
          <n-empty description="还没有外部 MCP 服务器" style="padding: 50px 0">
            <template #extra>
              <n-button size="small" @click="openCreate">立即添加</n-button>
            </template>
          </n-empty>
        </n-gi>
      </n-grid>
    </n-spin>

    <!-- 弹窗 -->
    <n-modal v-model:show="showModal" preset="card" style="width: 620px" :bordered="false"
      :title="editing.id ? '编辑外部 MCP' : '新增外部 MCP'">
      <n-form label-placement="top">
        <div class="form-grid">
          <n-form-item label="名称" required>
            <n-input v-model:value="editing.name" placeholder="例如：企业知识库 MCP" />
          </n-form-item>
          <n-form-item label="传输协议">
            <n-select v-model:value="editing.transport" :options="[
              { label: 'SSE', value: 'sse' },
              { label: 'Streamable HTTP', value: 'http' }
            ]" />
          </n-form-item>
        </div>

        <n-form-item label="Endpoint URL" required>
          <n-input v-model:value="editing.endpointUrl" placeholder="https://mcp.example.com/sse" class="mono" />
        </n-form-item>

        <div class="form-grid">
          <n-form-item label="鉴权头名称">
            <n-input v-model:value="editing.authHeader" placeholder="Authorization" />
          </n-form-item>
          <n-form-item :label="editing.id && editing.hasAuthToken ? '鉴权 Token（留空不修改）' : '鉴权 Token'">
            <n-input v-model:value="editing.authToken" type="password" show-password-on="click"
              :placeholder="editing.hasAuthToken ? '已配置，留空则不修改' : 'Bearer xxx'" />
          </n-form-item>
        </div>

        <n-form-item label="描述">
          <n-input v-model:value="editing.description" type="textarea" :rows="2" placeholder="可选" />
        </n-form-item>

        <n-form-item label="启用">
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
  </div>
</template>

<style scoped>
.builtin-card {
  border-radius: 14px;
  background: linear-gradient(180deg, rgba(47, 92, 255, 0.035), transparent 120px);
  box-shadow: 0 1px 2px rgba(16, 24, 40, 0.04), 0 4px 16px rgba(16, 24, 40, 0.05);
}

.builtin-head {
  display: flex;
  align-items: center;
  gap: 13px;
  margin-bottom: 16px;
}

.builtin-icon {
  width: 44px;
  height: 44px;
  flex: none;
  border-radius: 12px;
  background: linear-gradient(135deg, rgba(47, 92, 255, 0.16), rgba(125, 75, 255, 0.14));
  color: #2f5cff;
  display: flex;
  align-items: center;
  justify-content: center;
}

.builtin-title-wrap {
  flex: 1;
  min-width: 0;
}

.builtin-title {
  font-size: 15.5px;
  font-weight: 650;
  display: flex;
  align-items: center;
  gap: 8px;
}

.builtin-sub {
  font-size: 12px;
  opacity: 0.5;
  margin-top: 3px;
}

.endpoint-box {
  display: flex;
  align-items: center;
  gap: 12px;
  padding: 11px 14px;
  border-radius: 9px;
  background: rgba(128, 140, 165, 0.09);
  flex-wrap: wrap;
}

.endpoint-label {
  font-size: 11.5px;
  opacity: 0.5;
  flex: none;
}

.endpoint-url {
  font-family: 'JetBrains Mono', Consolas, monospace;
  font-size: 12.5px;
  flex: 1;
  overflow: hidden;
  text-overflow: ellipsis;
}

.tool-section {
  margin-top: 16px;
}

.section-label {
  display: flex;
  align-items: center;
  gap: 6px;
  font-size: 12.5px;
  font-weight: 600;
  opacity: 0.72;
  margin-bottom: 10px;
}

.tool-grid {
  display: grid;
  grid-template-columns: repeat(auto-fill, minmax(230px, 1fr));
  gap: 10px;
}

.tool-item {
  padding: 10px 12px;
  border-radius: 9px;
  border: 1px solid rgba(128, 140, 165, 0.16);
  background: rgba(128, 140, 165, 0.03);
}

.tool-name {
  display: flex;
  align-items: center;
  gap: 6px;
  font-family: 'JetBrains Mono', Consolas, monospace;
  font-size: 12px;
  font-weight: 600;
  color: #2f5cff;
}

.tool-desc {
  font-size: 11.5px;
  opacity: 0.55;
  margin-top: 4px;
  line-height: 1.45;
}

.cfg-head {
  display: flex;
  align-items: center;
  justify-content: space-between;
  font-size: 12.5px;
  font-weight: 570;
  margin-bottom: 7px;
  opacity: 0.8;
}

:deep(.cfg-code) {
  display: block;
  border-radius: 9px;
  background: rgba(20, 24, 36, 0.92);
  padding: 12px 14px;
  font-size: 11.5px;
  line-height: 1.55;
  max-height: 220px;
  overflow: auto;
  /* 深色底 + 固定亮色字：不跟随主题，避免出现深底深字看不清 */
  color: #d7deea;
}

:deep(.cfg-code code) {
  color: #d7deea;
  background: transparent;
}

:deep(.cfg-code .hljs-attr),
:deep(.cfg-code .hljs-attribute) {
  color: #82c7ff;
}

:deep(.cfg-code .hljs-string) {
  color: #9be49b;
}

:deep(.cfg-code .hljs-number),
:deep(.cfg-code .hljs-literal) {
  color: #ffbe7a;
}

:deep(.cfg-code .hljs-punctuation) {
  color: #9aa6bb;
}

.ext-head {
  display: flex;
  align-items: center;
  justify-content: space-between;
  margin: 24px 0 14px;
}

.ext-title {
  font-size: 16px;
  font-weight: 620;
  margin: 0;
}

.ext-sub {
  font-size: 12.5px;
  opacity: 0.55;
  margin-top: 3px;
}

.mcp-card {
  border-radius: 12px;
  box-shadow: 0 1px 2px rgba(16, 24, 40, 0.04), 0 4px 14px rgba(16, 24, 40, 0.05);
  height: 100%;
  transition: transform 0.18s, box-shadow 0.18s;
}

.mcp-card:hover {
  transform: translateY(-2px);
  box-shadow: 0 4px 10px rgba(16, 24, 40, 0.06), 0 12px 26px rgba(16, 24, 40, 0.08);
}

.mcp-head {
  display: flex;
  align-items: center;
  gap: 11px;
  margin-bottom: 14px;
}

.mcp-icon {
  width: 36px;
  height: 36px;
  flex: none;
  border-radius: 10px;
  background: rgba(18, 184, 134, 0.11);
  color: #12b886;
  display: flex;
  align-items: center;
  justify-content: center;
}

.mcp-title-wrap {
  flex: 1;
  min-width: 0;
}

.mcp-title {
  font-size: 14px;
  font-weight: 620;
  overflow: hidden;
  text-overflow: ellipsis;
  white-space: nowrap;
}

.mcp-sub {
  font-size: 11.5px;
  opacity: 0.45;
  margin-top: 2px;
}

.mcp-meta {
  display: flex;
  flex-direction: column;
  gap: 7px;
  padding: 11px 0 13px;
  border-top: 1px solid rgba(128, 140, 165, 0.12);
}

.meta-line {
  display: flex;
  align-items: center;
  gap: 10px;
  font-size: 12px;
}

.meta-key {
  width: 64px;
  flex: none;
  opacity: 0.45;
}

.meta-val {
  flex: 1;
  overflow: hidden;
  text-overflow: ellipsis;
  white-space: nowrap;
}

.mcp-actions {
  display: flex;
  gap: 7px;
  justify-content: flex-end;
  border-top: 1px solid rgba(128, 140, 165, 0.12);
  padding-top: 11px;
}

.form-grid {
  display: grid;
  grid-template-columns: 1fr 1fr;
  gap: 0 16px;
}
</style>
