<script setup lang="ts">
import { computed, onMounted, onUnmounted, ref } from 'vue'
import { useRouter } from 'vue-router'
import { NIcon, NModal, NForm, NFormItem, NSelect, NInput, NButton, NAlert, useMessage } from 'naive-ui'
import { SparklesOutline } from '@vicons/ionicons5'
import { api } from '@/api'

interface DsItem { id: number; name: string; dbType: number }
interface MetadataTree { tables: { name: string }[] }
interface AiResult {
  sql: string
  suggestedName: string
  suggestedCode: string
  explanation?: string
  parameters: string[]
}

const router = useRouter()
const message = useMessage()

const show = ref(false)
const loading = ref(false)
const saving = ref(false)

const dsOptions = ref<{ label: string; value: number }[]>([])
const dataSourceId = ref<number | null>(null)
const tableOptions = ref<{ label: string; value: string }[]>([])
const tables = ref<string[]>([])
const prompt = ref('')

const result = ref<AiResult | null>(null)
const name = ref('')
const code = ref('')

const canGenerate = computed(() =>
  !!dataSourceId.value && prompt.value.trim().length >= 4)

async function open() {
  show.value = true
  if (!dsOptions.value.length) {
    try {
      const r = await api.get<{ items: DsItem[] }>('/datasources', { pageIndex: 1, pageSize: 200 })
      dsOptions.value = r.items.map((d) => ({ label: d.name, value: d.id }))
    } catch { /* 列表加载失败时保持空，选择框可重试 */ }
  }
}

async function onDsChange(id: number) {
  tables.value = []
  tableOptions.value = []
  if (!id) return
  try {
    const r = await api.get<MetadataTree>(`/datasources/${id}/metadata`)
    tableOptions.value = r.tables.map((t) => ({ label: t.name, value: t.name }))
  } catch { /* 无元数据时允许走“自动挑表” */ }
}

async function generate() {
  if (!canGenerate.value || loading.value) return
  loading.value = true
  result.value = null
  try {
    const r = await api.post<AiResult>('/ai/generate-template', {
      dataSourceId: dataSourceId.value,
      description: prompt.value.trim(),
      tableNames: tables.value.length ? tables.value : null
    }, { timeout: 360000 })
    result.value = r
    name.value = r.suggestedName || 'AI 生成报表'
    code.value = r.suggestedCode || `AI_${Date.now()}`
  } catch (e: any) {
    message.error(e?.response?.data?.message || e?.message || '生成失败，请稍后重试')
  } finally {
    loading.value = false
  }
}

function guessParamType(param: string) {
  const n = param.replace(/^@/, '')
  const isDate = /date|time|day|month|year|start|end|from|to/i.test(n)
  return { n, isDate }
}

async function save() {
  if (!result.value || !dataSourceId.value || saving.value) return
  if (!name.value.trim() || !code.value.trim()) {
    message.warning('请填写报表名称与模板编码')
    return
  }
  saving.value = true
  try {
    const parameters = result.value.parameters.map((p) => {
      const { n, isDate } = guessParamType(p)
      return {
        paramName: n,
        paramType: isDate ? 5 : 0,
        sourceType: 0,
        defaultValue: isDate ? new Date().toISOString().slice(0, 10) : null,
        fixedValue: null,
        isRequired: true,
        description: null
      }
    })
    await api.post('/templates', {
      id: null,
      code: code.value.trim(),
      name: name.value.trim(),
      dataSourceId: dataSourceId.value,
      sqlContent: result.value.sql,
      description: result.value.explanation?.slice(0, 500) || prompt.value.trim(),
      category: 'AI 快速创建',
      outputType: 0,
      parameters
    })
    message.success(`模板「${name.value.trim()}」已创建`)
    close()
    router.push('/templates')
  } catch (e: any) {
    message.error(e?.response?.data?.message || e?.message || '保存失败')
  } finally {
    saving.value = false
  }
}

function close() {
  show.value = false
  result.value = null
  prompt.value = ''
  tables.value = []
}

// ===== 悬浮球拖动：位置存 localStorage，下次进来还在原地 =====
const FAB_SIZE = 58
const fabPos = ref<{ x: number; y: number } | null>(null)
const fabDragging = ref(false)
let dragStart = { x: 0, y: 0, ox: 0, oy: 0 }
let dragMoved = false

function clampPos(x: number, y: number) {
  const maxX = Math.max(0, window.innerWidth - FAB_SIZE - 4)
  const maxY = Math.max(0, window.innerHeight - FAB_SIZE - 4)
  return { x: Math.min(Math.max(4, x), maxX), y: Math.min(Math.max(4, y), maxY) }
}

try {
  const saved = localStorage.getItem('ai-fab-pos')
  if (saved) {
    const p = JSON.parse(saved)
    if (typeof p?.x === 'number' && typeof p?.y === 'number') fabPos.value = clampPos(p.x, p.y)
  }
} catch { /* 存储不可用时用默认位置 */ }

const fabStyle = computed(() => {
  if (!fabPos.value) return {}
  return { left: `${fabPos.value.x}px`, top: `${fabPos.value.y}px`, right: 'auto', bottom: 'auto' }
})

function onFabPointerDown(e: PointerEvent) {
  if (e.button !== 0) return
  const rect = (e.currentTarget as HTMLElement).getBoundingClientRect()
  dragStart = { x: e.clientX, y: e.clientY, ox: rect.left, oy: rect.top }
  dragMoved = false
  fabDragging.value = true
  ;(e.currentTarget as HTMLElement).setPointerCapture(e.pointerId)
}

function onFabPointerMove(e: PointerEvent) {
  if (!fabDragging.value) return
  const dx = e.clientX - dragStart.x
  const dy = e.clientY - dragStart.y
  // 位移超过 4px 才当作拖动，避免点一下就被认成拖拽
  if (!dragMoved && Math.abs(dx) + Math.abs(dy) < 4) return
  dragMoved = true
  fabPos.value = clampPos(dragStart.ox + dx, dragStart.oy + dy)
}

function onFabPointerUp(e: PointerEvent) {
  if (!fabDragging.value) return
  fabDragging.value = false
  try { (e.currentTarget as HTMLElement).releasePointerCapture(e.pointerId) } catch { /* 忽略 */ }
  if (dragMoved && fabPos.value) localStorage.setItem('ai-fab-pos', JSON.stringify(fabPos.value))
}

function onFabClick() {
  if (dragMoved) { dragMoved = false; return }
  open()
}

function onWindowResize() {
  if (fabPos.value) fabPos.value = clampPos(fabPos.value.x, fabPos.value.y)
}

onMounted(() => window.addEventListener('resize', onWindowResize))
onUnmounted(() => window.removeEventListener('resize', onWindowResize))
</script>

<template>
  <button
    class="ai-fab"
    :class="{ 'is-dragging': fabDragging }"
    :style="fabStyle"
    title="AI 快速创建报表（按住可拖动）"
    @pointerdown="onFabPointerDown"
    @pointermove="onFabPointerMove"
    @pointerup="onFabPointerUp"
    @pointercancel="onFabPointerUp"
    @click="onFabClick"
  >
    <n-icon :size="22"><SparklesOutline /></n-icon>
    <span class="ai-fab-label">AI</span>
  </button>

  <n-modal
    v-model:show="show"
    preset="card"
    title="AI 快速创建报表"
    :bordered="false"
    style="width: 600px; max-width: 92vw"
    @close="close"
  >
    <n-form label-placement="top" :show-feedback="false">
      <n-form-item label="数据源">
        <n-select
          v-model:value="dataSourceId"
          :options="dsOptions"
          filterable
          placeholder="选择业务数据源"
          @update:value="onDsChange"
        />
      </n-form-item>
      <n-form-item label="限定表（可选）" style="margin-top: 12px">
        <n-select
          v-model:value="tables"
          :options="tableOptions"
          multiple
          filterable
          clearable
          :max-tag-count="3"
          :disabled="!dataSourceId"
          placeholder="可多选；不选则由 AI 从全部表中自动挑选"
        />
      </n-form-item>
      <n-form-item label="需求描述" style="margin-top: 12px">
        <n-input
          v-model:value="prompt"
          type="textarea"
          :rows="4"
          placeholder="例如：统计每个学校最近一个月的入库单数量和总金额，包含供应商报价与入库明细"
        />
      </n-form-item>
    </n-form>

    <n-alert v-if="loading" type="warning" :bordered="false" style="margin-top: 8px">
      正在生成，表较多时会先自动挑选相关表，复杂需求可能需要 1–3 分钟，请勿关闭。
    </n-alert>

    <div v-if="result" class="ai-result">
      <div class="ai-result-head">
        <n-input v-model:value="name" size="small" placeholder="报表名称" style="flex: 1" />
        <n-input v-model:value="code" size="small" placeholder="模板编码" style="width: 170px" />
      </div>
      <pre class="ai-sql">{{ result.sql }}</pre>
      <div v-if="result.explanation" class="ai-explain">{{ result.explanation }}</div>
      <div v-if="result.parameters.length" class="ai-params">
        参数：
        <code v-for="p in result.parameters" :key="p">{{ p }}</code>
      </div>
    </div>

    <template #footer>
      <div class="ai-footer">
        <n-button quaternary @click="close">取消</n-button>
        <template v-if="!result">
          <n-button type="primary" :loading="loading" :disabled="!canGenerate" @click="generate">
            开始生成
          </n-button>
        </template>
        <template v-else>
          <n-button quaternary :loading="loading" @click="generate">重新生成</n-button>
          <n-button type="primary" :loading="saving" @click="save">保存为模板</n-button>
        </template>
      </div>
    </template>
  </n-modal>
</template>

<style scoped>
.ai-fab {
  position: fixed;
  right: 28px;
  bottom: 30px;
  z-index: 1200;
  display: flex;
  align-items: center;
  justify-content: center;
  gap: 3px;
  width: 58px;
  height: 58px;
  border: none;
  border-radius: 50%;
  color: #fff;
  cursor: grab;
  touch-action: none;
  background: linear-gradient(135deg, #4f7cff 0%, #8b5cf6 100%);
  box-shadow: 0 8px 24px rgba(79, 124, 255, 0.42), 0 2px 6px rgba(0, 0, 0, 0.16);
  transition: transform 0.18s ease, box-shadow 0.18s ease;
}

.ai-fab:hover {
  transform: translateY(-3px) scale(1.05);
  box-shadow: 0 12px 30px rgba(79, 124, 255, 0.52), 0 3px 8px rgba(0, 0, 0, 0.2);
}

.ai-fab.is-dragging {
  transition: none;
  transform: none !important;
  cursor: grabbing;
  box-shadow: 0 10px 28px rgba(79, 124, 255, 0.5), 0 2px 6px rgba(0, 0, 0, 0.18);
  touch-action: none;
}

.ai-fab:active {
  transform: scale(0.96);
}

.ai-fab-label {
  font-size: 11px;
  font-weight: 700;
  letter-spacing: 0.5px;
}

.ai-result {
  margin-top: 14px;
  padding: 12px;
  border-radius: 8px;
  background: rgba(128, 140, 165, 0.08);
}

.ai-result-head {
  display: flex;
  gap: 8px;
  margin-bottom: 10px;
}

.ai-sql {
  max-height: 200px;
  margin: 0;
  padding: 10px;
  overflow: auto;
  font-family: 'JetBrains Mono', Consolas, monospace;
  font-size: 12px;
  line-height: 1.55;
  white-space: pre-wrap;
  word-break: break-all;
  border-radius: 6px;
  background: rgba(0, 0, 0, 0.16);
}

.ai-explain {
  margin-top: 8px;
  font-size: 12px;
  opacity: 0.7;
  line-height: 1.6;
}

.ai-params {
  margin-top: 8px;
  font-size: 12px;
  opacity: 0.75;
}

.ai-params code {
  margin-right: 6px;
  padding: 1px 6px;
  border-radius: 4px;
  background: rgba(79, 124, 255, 0.14);
  color: #4f7cff;
}

.ai-footer {
  display: flex;
  justify-content: flex-end;
  gap: 10px;
}
</style>
