<script setup lang="ts">
import { ref, computed } from 'vue'
import {
  NButton, NInput, NInputNumber, NCard, NTag, NAlert, NSpin, useMessage, NIcon, NEmpty, NTooltip
} from 'naive-ui'
import { PlayOutline, LinkOutline, DownloadOutline, RefreshOutline, KeyOutline, AlertCircleOutline } from '@vicons/ionicons5'

interface CallResult {
  status: number
  ok: boolean
  ms: number
  body: string
  extra?: string
}

const message = useMessage()
const origin = window.location.origin

const apiKey = ref('')
const baseUrl = ref(origin)
const templateId = ref<number | null>(15)
const paramsText = ref(JSON.stringify({
  schoolId: '0ffbd548-a78f-4003-a877-39620d937916',
  startDate: '2020-01-01',
  endDate: '2030-01-01'
}, null, 2))

const loading = ref(false)
const result = ref<CallResult | null>(null)
const templates = ref<any[]>([])
const templatesLoaded = ref(false)
const lastSignedUrl = ref('')

const root = computed(() => baseUrl.value.trim().replace(/\/+$/, ''))

function parseParams(): Record<string, unknown> | null {
  try {
    const v = JSON.parse(paramsText.value || '{}')
    if (v === null || typeof v !== 'object' || Array.isArray(v)) {
      message.warning('参数必须是 JSON 对象，例如 {"startDate":"2026-01-01"}')
      return null
    }
    return v as Record<string, unknown>
  } catch (e: any) {
    message.warning('参数 JSON 格式不正确：' + e.message)
    return null
  }
}

function requireKey(): boolean {
  if (!apiKey.value.trim()) {
    message.warning('请先填写 API Key')
    return false
  }
  return true
}

async function request(method: 'GET' | 'POST', path: string, body?: unknown, saveSignedUrl = false) {
  if (!requireKey()) return
  loading.value = true
  result.value = null
  if (saveSignedUrl) lastSignedUrl.value = ''
  const started = performance.now()
  try {
    const resp = await fetch(root.value + path, {
      method,
      headers: {
        'X-Api-Key': apiKey.value.trim(),
        ...(body !== undefined ? { 'Content-Type': 'application/json' } : {})
      },
      body: body !== undefined ? JSON.stringify(body) : undefined
    })
    const text = await resp.text()
    let pretty = text
    let parsed: any = null
    try {
      parsed = JSON.parse(text)
      pretty = JSON.stringify(parsed, null, 2)
    } catch {
      /* 非 JSON */
    }
    if (saveSignedUrl && parsed?.data?.url) lastSignedUrl.value = parsed.data.url
    result.value = {
      status: resp.status,
      ok: resp.ok,
      ms: Math.round(performance.now() - started),
      body: pretty,
      extra: resp.headers.get('content-disposition') || ''
    }
  } catch (e: any) {
    result.value = {
      status: 0,
      ok: false,
      ms: Math.round(performance.now() - started),
      body: '网络错误：' + (e.message || e)
    }
  } finally {
    loading.value = false
  }
}

async function loadTemplates() {
  if (!requireKey()) return
  templatesLoaded.value = false
  await request('GET', '/api/open/templates')
  if (result.value?.ok) {
    try {
      const parsed = JSON.parse(result.value.body)
      templates.value = parsed.data || []
      templatesLoaded.value = true
      message.success(`共 ${templates.value.length} 个可调用模板`)
    } catch {
      templates.value = []
    }
  }
}

function pickTemplate(id: number) {
  templateId.value = id
}

function preview() {
  const p = parseParams()
  if (!p || !templateId.value) return
  request('POST', `/api/open/reports/${templateId.value}/preview`, { parameters: p, maxRows: 20 })
}

function runJson() {
  const p = parseParams()
  if (!p || !templateId.value) return
  request('POST', `/api/open/reports/${templateId.value}/run`, {
    parameters: p, format: 'json', pageSize: 20, pageIndex: 1
  })
}

function runUrl() {
  const p = parseParams()
  if (!p || !templateId.value) return
  request('POST', `/api/open/reports/${templateId.value}/run`, {
    parameters: p, format: 'xlsx', delivery: 'url'
  }, true)
}

async function runFile() {
  if (!requireKey() || !templateId.value) return
  const p = parseParams()
  if (!p) return
  loading.value = true
  result.value = null
  const started = performance.now()
  try {
    const resp = await fetch(`${root.value}/api/open/reports/${templateId.value}/run`, {
      method: 'POST',
      headers: { 'X-Api-Key': apiKey.value.trim(), 'Content-Type': 'application/json' },
      body: JSON.stringify({ parameters: p, format: 'xlsx', delivery: 'file' })
    })
    const ms = Math.round(performance.now() - started)
    if (!resp.ok) {
      const text = await resp.text()
      result.value = { status: resp.status, ok: false, ms, body: text }
      return
    }
    const disposition = resp.headers.get('content-disposition') || ''
    const star = /filename\*=UTF-8''([^;]+)/i.exec(disposition)
    const plain = /filename="?([^";]+)"?/i.exec(disposition)
    const fileName = decodeURIComponent(star?.[1] ?? plain?.[1] ?? 'report.xlsx')
    const blob = await resp.blob()

    const a = document.createElement('a')
    a.href = URL.createObjectURL(blob)
    a.download = fileName
    a.click()
    URL.revokeObjectURL(a.href)

    result.value = {
      status: resp.status,
      ok: true,
      ms,
      body: `已直接下载文件：${fileName}\n大小：${(blob.size / 1024).toFixed(1)} KB`,
      extra: disposition
    }
  } catch (e: any) {
    result.value = { status: 0, ok: false, ms: Math.round(performance.now() - started), body: '网络错误：' + e.message }
  } finally {
    loading.value = false
  }
}

async function downloadSigned() {
  if (!lastSignedUrl.value) return
  loading.value = true
  const started = performance.now()
  try {
    const resp = await fetch(lastSignedUrl.value)
    const ms = Math.round(performance.now() - started)
    if (!resp.ok) {
      result.value = { status: resp.status, ok: false, ms, body: await resp.text() }
      return
    }
    const blob = await resp.blob()
    result.value = {
      status: resp.status,
      ok: true,
      ms,
      body: `签名链接下载成功\n大小：${(blob.size / 1024).toFixed(1)} KB\n地址：${lastSignedUrl.value}`
    }
  } catch (e: any) {
    result.value = { status: 0, ok: false, ms: Math.round(performance.now() - started), body: '网络错误：' + e.message }
  } finally {
    loading.value = false
  }
}

const statusTagType = computed(() => {
  if (!result.value) return 'default'
  if (result.value.status === 0) return 'error'
  if (result.value.ok) return 'success'
  if (result.value.status === 403) return 'warning'
  return 'error'
})

function curlExample() {
  return `curl -H "X-Api-Key: ${apiKey.value || 'dr_xxx'}" ${root.value}/api/open/templates`
}

async function copyCurl() {
  try {
    await navigator.clipboard.writeText(curlExample())
    message.success('已复制')
  } catch {
    message.warning('复制失败，请手动复制')
  }
}
</script>

<template>
  <div class="page">
    <div class="page-head">
      <div>
        <h2 class="page-title">API Key 测试台</h2>
        <p class="page-desc">
          直接用密钥调用开放接口，检查模板权限、密钥过期、文件下载是否正常。请求不经过登录态，完全模拟第三方系统。
        </p>
      </div>
      <n-tag type="info" :bordered="false">无需登录</n-tag>
    </div>

    <div class="grid">
      <n-card size="small" title="1. 测试配置">
        <div class="field">
          <label>API Key</label>
          <n-input
            v-model:value="apiKey"
            type="password"
            show-password-on="click"
            placeholder="dr_xxxxxxxx"
          />
        </div>
        <div class="field">
          <label>服务地址</label>
          <n-input v-model:value="baseUrl" placeholder="http://localhost:5000 或当前页面地址" />
        </div>
        <div class="field">
          <label>模板 ID</label>
          <n-input-number v-model:value="templateId" :min="1" style="width: 100%" placeholder="例如 15" />
        </div>
        <div class="field">
          <label>参数（JSON）</label>
          <n-input v-model:value="paramsText" type="textarea" :autosize="{ minRows: 5, maxRows: 10 }" class="mono" />
        </div>
        <div class="hint">
          curl 示例（可复制）：
          <code class="mono">{{ curlExample() }}</code>
          <n-button size="tiny" quaternary @click="copyCurl">复制</n-button>
        </div>
      </n-card>

      <n-card size="small" title="2. 快捷测试">
        <div class="actions">
          <n-button type="primary" :loading="loading" @click="loadTemplates">
            <template #icon><n-icon :component="RefreshOutline" /></template>
            获取可调用模板
          </n-button>
          <n-button :loading="loading" @click="preview">
            <template #icon><n-icon :component="PlayOutline" /></template>
            预览数据
          </n-button>
          <n-button :loading="loading" @click="runJson">生成 JSON</n-button>
          <n-button :loading="loading" @click="runUrl">
            <template #icon><n-icon :component="LinkOutline" /></template>
            生成下载链接
          </n-button>
          <n-button :loading="loading" @click="runFile">
            <template #icon><n-icon :component="DownloadOutline" /></template>
            直接下载文件
          </n-button>
          <n-button :disabled="!lastSignedUrl" :loading="loading" @click="downloadSigned">
            用签名链接下载
          </n-button>
        </div>

        <div v-if="templatesLoaded" class="templates">
          <div class="templates-title">该密钥可调用的模板（点击选中）：</div>
          <div class="template-tags">
            <n-tag
              v-for="t in templates"
              :key="t.id"
              :type="templateId === t.id ? 'primary' : 'default'"
              checkable
              :checked="templateId === t.id"
              @update:checked="pickTemplate(t.id)"
            >
              {{ t.name }}（#{{ t.id }}）
            </n-tag>
            <n-empty v-if="!templates.length" size="small" description="该密钥没有可调用的模板" />
          </div>
        </div>

        <div class="guide">
          <div class="guide-title">
            <n-icon :component="AlertCircleOutline" />
            过期与权限这样测
          </div>
          <ol>
            <li>
              过期：到「API 密钥」页编辑这个密钥，把「过期时间」改成 1 分钟后（或过去时间）。
              等时间到后再点上面的任意按钮，应返回 <code>401</code>，提示“API Key 已过期”。
            </li>
            <li>
              模板权限：把模板 ID 改成这个密钥**没有勾选**的模板（例如 #5），再点「预览数据」，
              应返回 <code>403</code>，错误码 <code>API_KEY_SCOPE_DENIED</code>。
            </li>
            <li>
              禁用：在「API 密钥」页把密钥「启用」关掉再调用，应返回 <code>401</code>。
            </li>
            <li>
              签名链接：点「生成下载链接」后，再用「用签名链接下载」验证；链接默认 30 分钟过期。
            </li>
          </ol>
        </div>
      </n-card>
    </div>

    <n-card size="small" title="3. 调用结果" class="result-card">
      <n-spin :show="loading">
        <div v-if="!result" class="result-empty">还没有调用，点上面的按钮开始测试</div>
        <template v-else>
          <div class="result-head">
            <n-tag :type="statusTagType" :bordered="false">
              HTTP {{ result.status || '网络错误' }}
            </n-tag>
            <span class="result-ms">{{ result.ms }} ms</span>
            <span v-if="result.extra" class="result-extra">{{ result.extra }}</span>
          </div>
          <pre class="result-body mono">{{ result.body }}</pre>
        </template>
      </n-spin>
    </n-card>
  </div>
</template>

<style scoped>
.page {
  padding: 16px;
  width: 100%;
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

.grid {
  display: grid;
  grid-template-columns: minmax(340px, 420px) 1fr;
  gap: 12px;
}

@media (max-width: 900px) {
  .grid {
    grid-template-columns: 1fr;
  }
}

.field {
  margin-bottom: 12px;
}

.field label {
  display: block;
  font-size: 12.5px;
  opacity: 0.7;
  margin-bottom: 4px;
}

.mono {
  font-family: ui-monospace, SFMono-Regular, Menlo, Consolas, monospace;
}

.hint {
  font-size: 12px;
  opacity: 0.75;
  line-height: 1.7;
  word-break: break-all;
}

.hint code {
  background: rgba(128, 140, 165, 0.12);
  padding: 2px 4px;
  border-radius: 3px;
}

.actions {
  display: flex;
  flex-wrap: wrap;
  gap: 8px;
}

.templates {
  margin-top: 14px;
}

.templates-title {
  font-size: 12.5px;
  opacity: 0.7;
  margin-bottom: 6px;
}

.template-tags {
  display: flex;
  flex-wrap: wrap;
  gap: 6px;
}

.guide {
  margin-top: 16px;
  padding: 10px 12px;
  border-radius: 6px;
  background: rgba(128, 140, 165, 0.08);
  font-size: 12.5px;
  line-height: 1.8;
}

.guide-title {
  display: flex;
  align-items: center;
  gap: 6px;
  font-weight: 600;
  margin-bottom: 4px;
}

.guide ol {
  margin: 4px 0 0;
  padding-left: 18px;
}

.guide code {
  background: rgba(128, 140, 165, 0.15);
  padding: 1px 4px;
  border-radius: 3px;
}

.result-card {
  margin-top: 12px;
}

.result-empty {
  padding: 18px 0;
  text-align: center;
  font-size: 13px;
  opacity: 0.55;
}

.result-head {
  display: flex;
  align-items: center;
  gap: 10px;
  margin-bottom: 8px;
  flex-wrap: wrap;
}

.result-ms {
  font-size: 12px;
  opacity: 0.6;
}

.result-extra {
  font-size: 12px;
  opacity: 0.6;
  word-break: break-all;
}

.result-body {
  margin: 0;
  padding: 10px 12px;
  border-radius: 6px;
  background: rgba(128, 140, 165, 0.08);
  font-size: 12px;
  line-height: 1.6;
  max-height: 420px;
  overflow: auto;
  white-space: pre-wrap;
  word-break: break-all;
}
</style>
