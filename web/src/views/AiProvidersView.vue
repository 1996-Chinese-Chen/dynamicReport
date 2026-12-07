<script setup lang="ts">
import { ref, onMounted, h } from 'vue'
import {
  NButton, NIcon, NCard, NGrid, NGi, NTag, NModal, NForm, NFormItem, NInput,
  NSelect, NInputNumber, NSwitch, NPopconfirm, NTooltip, useMessage, NEmpty,
  NAlert, NSpin, NSlider
} from 'naive-ui'
import {
  AddOutline, SparklesOutline, CreateOutline, TrashOutline, FlashOutline,
  CheckmarkCircleOutline, CloseCircleOutline
} from '@vicons/ionicons5'
import { api, AI_PROVIDER_TYPES, type AiProviderItem } from '@/api'

const message = useMessage()

const loading = ref(false)
const list = ref<AiProviderItem[]>([])

const showModal = ref(false)
const saving = ref(false)
const testing = ref(false)
const loadingModels = ref(false)
const modelOptions = ref<{ label: string; value: string }[]>([])
const testResult = ref<{ ok: boolean; msg: string } | null>(null)
const editing = ref<any>({
  id: null, name: '', providerType: 1, endpointUrl: '', apiKey: '',
  modelName: 'deepseek-chat', maxTokens: 4096, temperature: 0.3,
  systemPrompt: '', isDefault: false, isActive: true, hasApiKey: false
})

const defaultEndpoints: Record<number, { url: string; model: string }> = {
  0: { url: 'https://api.openai.com/v1', model: 'gpt-4o-mini' },
  1: { url: 'https://api.deepseek.com/v1', model: 'deepseek-chat' },
  2: { url: 'http://localhost:11434/v1', model: 'qwen2.5:7b' },
  3: { url: '', model: '' }
}

async function load() {
  loading.value = true
  try {
    list.value = await api.get<AiProviderItem[]>('/ai/providers')
  } catch (e: any) {
    message.error(e.message)
  } finally {
    loading.value = false
  }
}

onMounted(load)

function openCreate() {
  editing.value = {
    id: null, name: '', providerType: 1, endpointUrl: defaultEndpoints[1].url,
    apiKey: '', modelName: defaultEndpoints[1].model, maxTokens: 8192,
    temperature: 0.3, systemPrompt: '', isDefault: list.value.length === 0,
    isActive: true, hasApiKey: false
  }
  testResult.value = null
  modelOptions.value = []
  showModal.value = true
}

function openEdit(row: AiProviderItem) {
  editing.value = {
    id: row.id, name: row.name, providerType: row.providerType,
    endpointUrl: row.endpointUrl, apiKey: '', modelName: row.modelName,
    maxTokens: row.maxTokens, temperature: row.temperature,
    systemPrompt: '', isDefault: row.isDefault, isActive: row.isActive,
    hasApiKey: row.hasApiKey
  }
  // 已保存的模型名也放进候选，保证下拉能直接看到当前值
  modelOptions.value = row.modelName ? [{ label: row.modelName, value: row.modelName }] : []
  // 拉取详情拿 systemPrompt
  api.get<any>(`/ai/providers/${row.id}`).then((d) => {
    editing.value.systemPrompt = d.systemPrompt || ''
  }).catch(() => {})
  testResult.value = null
  showModal.value = true
}

function onTypeChange(v: number) {
  modelOptions.value = []
  const d = defaultEndpoints[v]
  if (d) {
    if (!editing.value.endpointUrl || Object.values(defaultEndpoints).some((x) => x.url === editing.value.endpointUrl)) {
      editing.value.endpointUrl = d.url
    }
    if (!editing.value.modelName) editing.value.modelName = d.model
  }
}

async function fetchModels() {
  if (!editing.value.endpointUrl && editing.value.providerType === 3)
    return message.warning('请先填写 Endpoint URL')
  loadingModels.value = true
  try {
    const models = await api.post<string[]>('/ai/providers/models', {
      providerType: editing.value.providerType,
      endpointUrl: editing.value.endpointUrl || null,
      apiKey: editing.value.apiKey || null
    })
    if (!models.length) {
      message.warning('该服务商没有返回模型列表，请手动填写模型名')
      return
    }
    modelOptions.value = models.map((m) => ({ label: m, value: m }))
    if (!editing.value.modelName) editing.value.modelName = models[0]
    message.success(`获取到 ${models.length} 个可用模型`)
  } catch (e: any) {
    message.error(e.message)
  } finally {
    loadingModels.value = false
  }
}

async function save() {
  if (!editing.value.name.trim()) return message.warning('请填写配置名称')
  if (!editing.value.modelName.trim()) return message.warning('请填写模型名')
  saving.value = true
  try {
    await api.post('/ai/providers', {
      id: editing.value.id,
      name: editing.value.name,
      providerType: editing.value.providerType,
      endpointUrl: editing.value.endpointUrl,
      apiKey: editing.value.apiKey || null,
      modelName: editing.value.modelName,
      maxTokens: editing.value.maxTokens,
      temperature: editing.value.temperature,
      systemPrompt: editing.value.systemPrompt || null,
      isDefault: editing.value.isDefault,
      isActive: editing.value.isActive
    })
    message.success('已保存')
    showModal.value = false
    load()
  } catch (e: any) {
    message.error(e.message)
  } finally {
    saving.value = false
  }
}

async function doTest() {
  testing.value = true
  testResult.value = null
  try {
    const r = await api.post<any>('/ai/providers/test', {
      providerType: editing.value.providerType,
      endpointUrl: editing.value.endpointUrl,
      apiKey: editing.value.apiKey || null,
      modelName: editing.value.modelName
    })
    testResult.value = { ok: r.success, msg: r.success ? `连接成功（${r.elapsedMs}ms）` : r.message }
  } catch (e: any) {
    testResult.value = { ok: false, msg: e.message }
  } finally {
    testing.value = false
  }
}

async function remove(row: AiProviderItem) {
  try {
    await api.del(`/ai/providers/${row.id}`)
    message.success('已删除')
    load()
  } catch (e: any) {
    message.error(e.message)
  }
}

async function setDefault(row: AiProviderItem) {
  try {
    await api.post('/ai/providers', {
      id: row.id, name: row.name, providerType: row.providerType,
      endpointUrl: row.endpointUrl, apiKey: null, modelName: row.modelName,
      maxTokens: row.maxTokens, temperature: row.temperature,
      isDefault: true, isActive: row.isActive
    })
    message.success('已设为默认')
    load()
  } catch (e: any) {
    message.error(e.message)
  }
}

function typeLabel(v: number) {
  return AI_PROVIDER_TYPES.find((t) => t.value === v)?.label || '自定义'
}
</script>

<template>
  <div class="page-container">
    <div class="page-header">
      <div>
        <h2 class="page-title">AI 配置</h2>
        <div class="page-subtitle">每个租户可接入自己的大模型，用于 AI 生成报表 SQL</div>
      </div>
      <n-button type="primary" @click="openCreate">
        <template #icon><n-icon :component="AddOutline" /></template>
        新增配置
      </n-button>
    </div>

    <n-alert type="info" :bordered="false" style="margin-bottom: 16px">
      AI 配置仅用于「AI 生成 SQL」功能。填写好 Endpoint 与 API Key 后，可在模板编辑器里用自然语言生成查询语句。
      内置的 MCP Server 由平台自身提供，无需在此配置。
    </n-alert>

    <n-spin :show="loading">
      <n-grid :cols="24" :x-gap="16" :y-gap="16" responsive="screen" item-responsive>
        <n-gi v-for="p in list" :key="p.id" :span="24" :m="12" :l="8">
          <n-card :bordered="false" class="ai-card">
            <div class="ai-head">
              <div class="ai-icon">
                <n-icon :component="SparklesOutline" :size="19" />
              </div>
              <div class="ai-title-wrap">
                <div class="ai-title">
                  {{ p.name }}
                  <n-tag v-if="p.isDefault" size="tiny" type="success" :bordered="false">默认</n-tag>
                </div>
                <div class="ai-sub">{{ typeLabel(p.providerType) }} · {{ p.modelName }}</div>
              </div>
            </div>

            <div class="ai-meta">
              <div class="meta-line">
                <span class="meta-key">Endpoint</span>
                <span class="meta-val mono">{{ p.endpointUrl || '—' }}</span>
              </div>
              <div class="meta-line">
                <span class="meta-key">API Key</span>
                <span class="meta-val">
                  <n-tag size="tiny" :type="p.hasApiKey ? 'success' : 'warning'" :bordered="false">
                    {{ p.hasApiKey ? '已配置' : '未配置' }}
                  </n-tag>
                </span>
              </div>
              <div class="meta-line">
                <span class="meta-key">参数</span>
                <span class="meta-val">max {{ p.maxTokens }} tokens · temp {{ p.temperature }}</span>
              </div>
              <div class="meta-line">
                <span class="meta-key">状态</span>
                <span class="meta-val">
                  <n-tag size="tiny" :type="p.isActive ? 'success' : 'default'" :bordered="false">
                    {{ p.isActive ? '启用' : '停用' }}
                  </n-tag>
                </span>
              </div>
            </div>

            <div class="ai-actions">
              <n-button size="tiny" v-if="!p.isDefault" @click="setDefault(p)">设为默认</n-button>
              <n-button size="tiny" @click="openEdit(p)">
                <template #icon><n-icon :component="CreateOutline" /></template>
                编辑
              </n-button>
              <n-popconfirm @positive-click="remove(p)">
                <template #trigger>
                  <n-button size="tiny" type="error" quaternary>
                    <template #icon><n-icon :component="TrashOutline" /></template>
                  </n-button>
                </template>
                确认删除该配置？
              </n-popconfirm>
            </div>
          </n-card>
        </n-gi>

        <n-gi v-if="!list.length && !loading" :span="24">
          <n-empty description="还没有 AI 配置，点击右上角新增" style="padding: 70px 0">
            <template #extra>
              <n-button size="small" @click="openCreate">立即添加</n-button>
            </template>
          </n-empty>
        </n-gi>
      </n-grid>
    </n-spin>

    <!-- 编辑弹窗 -->
    <n-modal v-model:show="showModal" preset="card" style="width: 660px" :bordered="false"
      :title="editing.id ? '编辑 AI 配置' : '新增 AI 配置'">
      <n-form label-placement="top">
        <div class="form-grid">
          <n-form-item label="配置名称" required>
            <n-input v-model:value="editing.name" placeholder="例如：DeepSeek 官方" />
          </n-form-item>

          <n-form-item label="服务商" required>
            <n-select v-model:value="editing.providerType" :options="AI_PROVIDER_TYPES" @update:value="onTypeChange" />
          </n-form-item>
        </div>

        <n-form-item label="Endpoint（OpenAI 兼容地址，末尾为 /v1）">
          <n-input v-model:value="editing.endpointUrl" placeholder="https://api.deepseek.com/v1" class="mono" />
        </n-form-item>

        <n-form-item :label="editing.id && editing.hasApiKey ? 'API Key（留空表示不修改）' : 'API Key'">
          <n-input v-model:value="editing.apiKey" type="password" show-password-on="click"
            :placeholder="editing.hasApiKey ? '已配置，留空则不修改' : 'sk-...'" />
        </n-form-item>

        <div class="form-grid">
          <n-form-item label="模型名" required>
            <div class="model-row">
              <n-select
                v-model:value="editing.modelName"
                :options="modelOptions"
                filterable
                tag
                clearable
                placeholder="点右侧「获取模型」选择，或手动输入"
                style="flex: 1"
              />
              <n-button :loading="loadingModels" @click="fetchModels">获取模型</n-button>
            </div>
          </n-form-item>
          <n-form-item label="最大 Token（推理模型建议 ≥ 8192）">
            <n-input-number v-model:value="editing.maxTokens" :min="256" :max="128000" :step="512" style="width: 100%" />
          </n-form-item>
        </div>

        <n-form-item :label="`Temperature：${editing.temperature}`">
          <n-slider v-model:value="editing.temperature" :min="0" :max="1" :step="0.05" />
        </n-form-item>

        <n-form-item label="系统提示词（可选，留空使用内置 SQL 专家提示词）">
          <n-input v-model:value="editing.systemPrompt" type="textarea" :rows="3"
            placeholder="可自定义生成 SQL 的风格与约束" />
        </n-form-item>

        <div class="form-grid">
          <n-form-item label="设为默认">
            <n-switch v-model:value="editing.isDefault" />
          </n-form-item>
          <n-form-item label="启用">
            <n-switch v-model:value="editing.isActive" />
          </n-form-item>
        </div>

        <div class="test-row">
          <n-button :loading="testing" @click="doTest">
            <template #icon><n-icon :component="FlashOutline" /></template>
            测试连通性
          </n-button>
          <div v-if="testResult" class="test-result" :class="testResult.ok ? 'ok' : 'err'">
            <n-icon :component="testResult.ok ? CheckmarkCircleOutline : CloseCircleOutline" />
            {{ testResult.msg }}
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
  </div>
</template>

<style scoped>
.model-row {
  display: flex;
  gap: 8px;
  width: 100%;
}

.ai-card {
  border-radius: 12px;
  box-shadow: 0 1px 2px rgba(16, 24, 40, 0.04), 0 4px 14px rgba(16, 24, 40, 0.05);
  transition: transform 0.18s, box-shadow 0.18s;
  height: 100%;
}

.ai-card:hover {
  transform: translateY(-2px);
  box-shadow: 0 4px 10px rgba(16, 24, 40, 0.06), 0 12px 26px rgba(16, 24, 40, 0.08);
}

.ai-head {
  display: flex;
  align-items: center;
  gap: 11px;
  margin-bottom: 15px;
}

.ai-icon {
  width: 38px;
  height: 38px;
  flex: none;
  border-radius: 10px;
  background: linear-gradient(135deg, rgba(125, 75, 255, 0.16), rgba(47, 92, 255, 0.13));
  color: #7d4bff;
  display: flex;
  align-items: center;
  justify-content: center;
}

.ai-title {
  font-size: 14.5px;
  font-weight: 620;
  display: flex;
  align-items: center;
  gap: 7px;
}

.ai-sub {
  font-size: 11.5px;
  opacity: 0.5;
  margin-top: 2px;
}

.ai-meta {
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
  width: 66px;
  flex: none;
  opacity: 0.45;
}

.meta-val {
  flex: 1;
  overflow: hidden;
  text-overflow: ellipsis;
  white-space: nowrap;
}

.ai-actions {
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

.test-row {
  display: flex;
  align-items: center;
  gap: 12px;
}

.test-result {
  display: flex;
  align-items: center;
  gap: 6px;
  font-size: 12.5px;
  padding: 6px 11px;
  border-radius: 7px;
}

.test-result.ok {
  background: rgba(18, 184, 134, 0.1);
  color: #12b886;
}

.test-result.err {
  background: rgba(250, 82, 82, 0.09);
  color: #fa5252;
}
</style>
