<script setup lang="ts">
import { ref, computed, onMounted, h } from 'vue'
import {
  NButton, NIcon, NInput, NInputNumber, NSelect, NTag, NDataTable, NSwitch,
  NModal, NForm, NFormItem, useMessage, useDialog, NAlert, NTooltip, NEmpty,
  NCheckbox, NCheckboxGroup, NSpace
} from 'naive-ui'
import type { DataTableColumns } from 'naive-ui'
import { AddOutline, PlayOutline, TrashOutline, CreateOutline, TimeOutline } from '@vicons/ionicons5'
import { api } from '@/api'

interface ScheduleItem {
  id: number
  name: string
  templateId: number
  templateName: string
  cron: string
  cronText: string
  timeZone: string
  format: string
  isActive: boolean
  lastRunAt?: string | null
  nextRunAt?: string | null
  lastStatus?: string | null
  lastError?: string | null
  parametersJson?: string | null
  channelsJson?: string | null
}

const message = useMessage()
const dialog = useDialog()

const loading = ref(false)
const rows = ref<ScheduleItem[]>([])
const templates = ref<{ label: string; value: number }[]>([])

const showEdit = ref(false)
const saving = ref(false)
const editingId = ref<number | null>(null)
const runningId = ref<number | null>(null)

const form = ref({
  name: '',
  templateId: null as number | null,
  frequency: 'daily' as 'hourly' | 'daily' | 'weekly' | 'monthly' | 'custom',
  hour: 8,
  minute: 0,
  weekday: 1,
  day: 1,
  customCron: '0 8 * * *',
  format: 'xlsx',
  parametersJson: '{}',
  channelTypes: [] as string[],
  emails: '',
  feishuWebhook: '',
  feishuSecret: '',
  feishuAppId: '',
  feishuAppSecret: '',
  feishuChatId: '',
  dingtalkWebhook: '',
  dingtalkSecret: '',
  isActive: true
})

const cronPreview = computed(() => {
  const m = form.value.minute
  const h = form.value.hour
  switch (form.value.frequency) {
    case 'hourly': return '0 * * * *'
    case 'daily': return `${m} ${h} * * *`
    case 'weekly': return `${m} ${h} * * ${form.value.weekday}`
    case 'monthly': return `${m} ${h} ${form.value.day} * *`
    default: return form.value.customCron
  }
})

function fmtTime(v?: string | null) {
  if (!v) return '-'
  const s = v.endsWith('Z') || v.includes('+') ? v : v + 'Z'
  return new Date(s).toLocaleString()
}

const CHANNEL_NAMES: Record<string, string> = {
  email: '邮件',
  feishu: '飞书',
  feishuApp: '飞书应用',
  dingtalk: '钉钉'
}

// 执行参数里可用的时间占位符，点击即可复制
const placeholders = [
  { text: '{{today}}', desc: '今天' },
  { text: '{{today-7d}}', desc: '7 天前' },
  { text: '{{today+1d}}', desc: '明天' },
  { text: '{{now}}', desc: '此刻' },
  { text: '{{weekStart}}', desc: '本周一' },
  { text: '{{monthStart}}', desc: '本月 1 日' },
  { text: '{{monthEnd}}', desc: '本月末' }
]

const paramExample = '{"start":"{{today-7d}}","end":"{{today}}"}'
const paramFormatExample = '{{today:yyyyMMdd}}'
const paramOffsetExample = '{{now-2h}}'

async function copyPh(text: string) {
  try {
    if (navigator.clipboard && window.isSecureContext) {
      await navigator.clipboard.writeText(text)
    } else {
      const ta = document.createElement('textarea')
      ta.value = text
      ta.style.position = 'fixed'
      ta.style.opacity = '0'
      document.body.appendChild(ta)
      ta.select()
      document.execCommand('copy')
      document.body.removeChild(ta)
    }
    message.success('已复制 ' + text)
  } catch {
    message.warning('复制失败，请手动输入 ' + text)
  }
}

function channelsOf(r: ScheduleItem): string[] {
  try {
    const chs = JSON.parse(r.channelsJson || '[]')
    return (Array.isArray(chs) ? chs : [])
      .map((c: any) => CHANNEL_NAMES[c?.type] || '')
      .filter(Boolean)
  } catch { return [] }
}

function statusTag(s?: string | null) {
  if (s === 'success') return { type: 'success' as const, text: '成功' }
  if (s === 'failed') return { type: 'error' as const, text: '失败' }
  if (s === 'running') return { type: 'info' as const, text: '执行中' }
  return { type: 'default' as const, text: '未执行' }
}

const columns = computed<DataTableColumns<ScheduleItem>>(() => [
  { title: '任务名称', key: 'name', minWidth: 160, ellipsis: { tooltip: true } },
  { title: '报表模板', key: 'templateName', minWidth: 160, ellipsis: { tooltip: true } },
  {
    title: '频率', key: 'cronText', minWidth: 150,
    render: (r) => h('div', [
      h('div', r.cronText),
      h('div', { style: 'font-size:11px;opacity:.55;font-family:monospace' }, r.cron)
    ])
  },
  { title: '格式', key: 'format', width: 80, render: (r) => h(NTag, { size: 'small', bordered: false }, { default: () => r.format.toUpperCase() }) },
  {
    title: '推送渠道', key: 'channels', minWidth: 150,
    render: (r) => {
      const list = channelsOf(r)
      if (!list.length) return h('span', { style: 'font-size:12px;opacity:.4' }, '不推送')
      return h('div', { style: 'display:flex;gap:4px;flex-wrap:wrap' },
        list.map((x) => h(NTag, { size: 'small', type: 'info', bordered: false }, { default: () => x })))
    }
  },
  { title: '下次执行', key: 'nextRunAt', minWidth: 160, render: (r) => fmtTime(r.nextRunAt) },
  {
    title: '上次结果', key: 'lastStatus', minWidth: 140,
    render: (r) => {
      const t = statusTag(r.lastStatus)
      return h('div', [
        h(NTag, { size: 'small', type: t.type, bordered: false }, { default: () => t.text }),
        h('div', { style: 'font-size:11px;opacity:.55;margin-top:2px' }, fmtTime(r.lastRunAt))
      ])
    }
  },
  {
    title: '启用', key: 'isActive', width: 70,
    render: (r) => h(NSwitch, {
      size: 'small',
      value: r.isActive,
      'onUpdate:value': (v: boolean) => toggleActive(r, v)
    })
  },
  {
    title: '操作', key: 'actions', width: 200,
    render: (r) => h('div', { style: 'display:flex;gap:6px' }, [
      h(NButton, { size: 'tiny', onClick: () => openEdit(r) }, { default: () => '编辑' }),
      h(NButton, {
        size: 'tiny', type: 'primary', loading: runningId.value === r.id,
        onClick: () => runNow(r)
      }, { default: () => '立即执行' }),
      h(NButton, { size: 'tiny', type: 'error', quaternary: true, onClick: () => remove(r) }, { default: () => '删除' })
    ])
  }
])

async function load() {
  loading.value = true
  try {
    rows.value = await api.get<ScheduleItem[]>('/schedules')
  } catch (e: any) {
    message.error(e.message)
  } finally {
    loading.value = false
  }
}

async function loadTemplates() {
  try {
    const r = await api.get<any>('/templates', { pageIndex: 1, pageSize: 500 })
    templates.value = (r.items || []).map((t: any) => ({ label: `${t.name}（${t.code}）`, value: t.id }))
  } catch { /* 忽略 */ }
}

function resetForm() {
  form.value = {
    name: '', templateId: null, frequency: 'daily', hour: 8, minute: 0,
    weekday: 1, day: 1, customCron: '0 8 * * *', format: 'xlsx',
    parametersJson: '{}', channelTypes: [], emails: '', feishuWebhook: '', feishuSecret: '',
    feishuAppId: '', feishuAppSecret: '', feishuChatId: '',
    dingtalkWebhook: '', dingtalkSecret: '', isActive: true
  }
}

function openCreate() {
  editingId.value = null
  resetForm()
  showEdit.value = true
}

function openEdit(r: ScheduleItem) {
  editingId.value = r.id
  resetForm()
  form.value.name = r.name
  form.value.templateId = r.templateId
  form.value.format = r.format
  form.value.isActive = r.isActive
  form.value.parametersJson = r.parametersJson || '{}'
  form.value.customCron = r.cron

  // 反解常见 Cron，识别不了就用自定义
  const p = (r.cron || '').split(/\s+/)
  if (p.length === 5) {
    const [mi, ho, da, mo, we] = p
    if (ho === '*' && da === '*' && mo === '*' && we === '*' && mi === '0') {
      form.value.frequency = 'hourly'
    } else if (da === '*' && mo === '*' && we === '*' && /^\d+$/.test(mi) && /^\d+$/.test(ho)) {
      form.value.frequency = 'daily'
      form.value.minute = Number(mi)
      form.value.hour = Number(ho)
    } else if (da === '*' && mo === '*' && /^\d$/.test(we) && /^\d+$/.test(mi) && /^\d+$/.test(ho)) {
      form.value.frequency = 'weekly'
      form.value.minute = Number(mi)
      form.value.hour = Number(ho)
      form.value.weekday = Number(we)
    } else if (we === '*' && mo === '*' && /^\d+$/.test(da) && /^\d+$/.test(mi) && /^\d+$/.test(ho)) {
      form.value.frequency = 'monthly'
      form.value.minute = Number(mi)
      form.value.hour = Number(ho)
      form.value.day = Number(da)
    } else {
      form.value.frequency = 'custom'
    }
  }

  try {
    const chs = JSON.parse(r.channelsJson || '[]')
    const types: string[] = []
    for (const c of chs) {
      if (c.type === 'email') {
        form.value.emails = (c.to || []).join(',')
        types.push('email')
      }
      if (c.type === 'feishu') {
        form.value.feishuWebhook = c.webhook || ''
        form.value.feishuSecret = c.secret || ''
        types.push('feishu')
      }
      if (c.type === 'feishuApp') {
        form.value.feishuAppId = c.appId || ''
        form.value.feishuAppSecret = c.appSecret || ''
        form.value.feishuChatId = c.chatId || ''
        types.push('feishuApp')
      }
      if (c.type === 'dingtalk') {
        form.value.dingtalkWebhook = c.webhook || ''
        form.value.dingtalkSecret = c.secret || ''
        types.push('dingtalk')
      }
    }
    form.value.channelTypes = types
  } catch { /* 忽略 */ }

  showEdit.value = true
}

function buildChannels() {
  const list: any[] = []
  const types = form.value.channelTypes

  if (types.includes('email')) {
    const emails = form.value.emails.split(/[,;，；\s]+/).map((s) => s.trim()).filter(Boolean)
    if (emails.length) list.push({ type: 'email', to: emails })
  }
  if (types.includes('feishu') && form.value.feishuWebhook.trim()) {
    list.push({
      type: 'feishu',
      webhook: form.value.feishuWebhook.trim(),
      secret: form.value.feishuSecret.trim() || undefined
    })
  }
  if (types.includes('feishuApp') && form.value.feishuAppId.trim() &&
      form.value.feishuAppSecret.trim() && form.value.feishuChatId.trim()) {
    list.push({
      type: 'feishuApp',
      appId: form.value.feishuAppId.trim(),
      appSecret: form.value.feishuAppSecret.trim(),
      chatId: form.value.feishuChatId.trim()
    })
  }
  if (types.includes('dingtalk') && form.value.dingtalkWebhook.trim()) {
    list.push({
      type: 'dingtalk',
      webhook: form.value.dingtalkWebhook.trim(),
      secret: form.value.dingtalkSecret.trim() || undefined
    })
  }
  return list
}

async function save() {
  if (!form.value.templateId) return message.warning('请选择报表模板')
  if (!form.value.name.trim()) return message.warning('请填写任务名称')

  let parameters: any = {}
  try {
    parameters = JSON.parse(form.value.parametersJson || '{}')
    if (typeof parameters !== 'object' || Array.isArray(parameters)) throw new Error('必须是 JSON 对象')
  } catch (e: any) {
    return message.warning('执行参数格式不正确：' + e.message)
  }

  const t = form.value.channelTypes
  if (t.includes('email') && !form.value.emails.trim())
    return message.warning('请填写邮件收件人')
  if (t.includes('feishu') && !form.value.feishuWebhook.trim())
    return message.warning('请填写飞书群机器人 Webhook')
  if (t.includes('feishuApp') &&
      (!form.value.feishuAppId.trim() || !form.value.feishuAppSecret.trim() || !form.value.feishuChatId.trim()))
    return message.warning('飞书自建应用需填写 App ID、App Secret 和群 chat_id')
  if (t.includes('dingtalk') && !form.value.dingtalkWebhook.trim())
    return message.warning('请填写钉钉群机器人 Webhook')

  saving.value = true
  try {
    const payload = {
      templateId: form.value.templateId,
      name: form.value.name.trim(),
      cron: cronPreview.value,
      timeZone: 'Asia/Shanghai',
      format: form.value.format,
      parametersJson: JSON.stringify(parameters),
      channelsJson: JSON.stringify(buildChannels()),
      isActive: form.value.isActive
    }
    if (editingId.value) await api.put(`/schedules/${editingId.value}`, payload)
    else await api.post('/schedules', payload)
    message.success('已保存')
    showEdit.value = false
    await load()
  } catch (e: any) {
    message.error(e.message)
  } finally {
    saving.value = false
  }
}

async function toggleActive(r: ScheduleItem, v: boolean) {
  try {
    await api.put(`/schedules/${r.id}`, {
      templateId: r.templateId, name: r.name, cron: r.cron, timeZone: r.timeZone,
      format: r.format, parametersJson: r.parametersJson || '{}',
      channelsJson: r.channelsJson || '[]', isActive: v
    })
    r.isActive = v
    message.success(v ? '已启用' : '已停用')
    await load()
  } catch (e: any) {
    message.error(e.message)
  }
}

async function runNow(r: ScheduleItem) {
  runningId.value = r.id
  try {
    const res = await api.post<any>(`/schedules/${r.id}/run-now`)
    message.success(res.message || '执行完成')
    await load()
  } catch (e: any) {
    message.error(e.message)
  } finally {
    runningId.value = null
  }
}

function remove(r: ScheduleItem) {
  dialog.warning({
    title: '删除定时任务',
    content: `确定删除「${r.name}」吗？`,
    positiveText: '删除',
    negativeText: '取消',
    onPositiveClick: async () => {
      try {
        await api.del(`/schedules/${r.id}`)
        message.success('已删除')
        await load()
      } catch (e: any) {
        message.error(e.message)
      }
    }
  })
}

onMounted(async () => {
  await Promise.all([load(), loadTemplates()])
})
</script>

<template>
  <div class="page">
    <div class="page-head">
      <div>
        <h2 class="page-title">定时报表推送</h2>
        <p class="page-desc">按 Cron 定时生成报表，自动发送到邮件（附件）或飞书群（下载链接）。</p>
      </div>
      <n-button type="primary" @click="openCreate">
        <template #icon><n-icon :component="AddOutline" /></template>
        新建任务
      </n-button>
    </div>

    <n-alert type="info" :bordered="false" style="margin-bottom: 12px">
      勾选推送渠道后会出现对应配置：飞书群机器人需群设置 → 群机器人里的 Webhook；飞书自建应用需 App ID / App Secret（开放平台「凭证与基础信息」）、
      <code>im:message:send_as_bot</code> 权限和群 chat_id；钉钉在群设置 → 智能群助手 → 自定义机器人里拿 Webhook。
      邮件需服务端配置 <code>Smtp:Host / Port / User / Password / From</code>。点「立即执行」可马上验证推送是否成功。
    </n-alert>

    <n-data-table
      :columns="columns"
      :data="rows"
      :loading="loading"
      :bordered="false"
      :row-key="(r: ScheduleItem) => r.id"
      :scroll-x="1270"
      size="small"
    />

    <n-modal v-model:show="showEdit" preset="card" :title="editingId ? '编辑定时任务' : '新建定时任务'" style="width: 620px">
      <n-form label-placement="left" label-width="110">
        <n-form-item label="任务名称" required>
          <n-input v-model:value="form.name" placeholder="例如：每日入库汇总推送" />
        </n-form-item>
        <n-form-item label="报表模板" required>
          <n-select v-model:value="form.templateId" filterable :options="templates" placeholder="选择模板" />
        </n-form-item>

        <n-form-item label="执行频率" required>
          <div style="width: 100%">
            <n-select
              v-model:value="form.frequency"
              :options="[
                { label: '每小时', value: 'hourly' },
                { label: '每天', value: 'daily' },
                { label: '每周', value: 'weekly' },
                { label: '每月', value: 'monthly' },
                { label: '自定义 Cron', value: 'custom' }
              ]"
            />
            <div class="freq-row">
              <template v-if="form.frequency === 'daily' || form.frequency === 'weekly' || form.frequency === 'monthly'">
                <span>时间</span>
                <n-input-number v-model:value="form.hour" :min="0" :max="23" style="width: 90px" />
                <span>时</span>
                <n-input-number v-model:value="form.minute" :min="0" :max="59" style="width: 90px" />
                <span>分</span>
              </template>
              <template v-if="form.frequency === 'weekly'">
                <n-select
                  v-model:value="form.weekday"
                  style="width: 110px"
                  :options="[
                    { label: '周一', value: 1 }, { label: '周二', value: 2 }, { label: '周三', value: 3 },
                    { label: '周四', value: 4 }, { label: '周五', value: 5 }, { label: '周六', value: 6 },
                    { label: '周日', value: 0 }
                  ]"
                />
              </template>
              <template v-if="form.frequency === 'monthly'">
                <span>每月</span>
                <n-input-number v-model:value="form.day" :min="1" :max="28" style="width: 90px" />
                <span>日</span>
              </template>
              <template v-if="form.frequency === 'custom'">
                <n-input v-model:value="form.customCron" placeholder="0 8 * * *" style="width: 220px" />
              </template>
            </div>
            <div class="cron-hint">实际 Cron：<code>{{ cronPreview }}</code>（时区 Asia/Shanghai）</div>
          </div>
        </n-form-item>

        <n-form-item label="输出格式">
          <n-select
            v-model:value="form.format"
            :options="[
              { label: 'Excel（xlsx）', value: 'xlsx' },
              { label: 'CSV', value: 'csv' },
              { label: 'JSON', value: 'json' }
            ]"
          />
        </n-form-item>

        <n-form-item label="执行参数">
          <div style="width: 100%">
            <n-input v-model:value="form.parametersJson" type="textarea" :autosize="{ minRows: 3, maxRows: 6 }" class="mono" />
            <div class="ph-row">
              <span class="ph-label">时间占位符（点击复制）：</span>
              <n-tag
                v-for="p in placeholders"
                :key="p.text"
                size="small"
                :bordered="false"
                class="ph-tag"
                @click="copyPh(p.text)"
              >{{ p.text }}</n-tag>
            </div>
            <div class="cron-hint">
              参数值里可直接写占位符，执行时按任务时区解析。例如最近一周：<code>{{ paramExample }}</code>；
              自定义格式 <code>{{ paramFormatExample }}</code>、时间偏移 <code>{{ paramOffsetExample }}</code>。
            </div>
          </div>
        </n-form-item>

        <n-form-item label="推送渠道">
          <div style="width: 100%">
            <n-checkbox-group v-model:value="form.channelTypes">
              <n-space :size="18">
                <n-checkbox value="feishu" label="飞书群机器人" />
                <n-checkbox value="feishuApp" label="飞书自建应用" />
                <n-checkbox value="dingtalk" label="钉钉群机器人" />
                <n-checkbox value="email" label="邮件" />
              </n-space>
            </n-checkbox-group>
            <div class="cron-hint">可多选；都不勾选则只生成报表文件，不推送。</div>
          </div>
        </n-form-item>

        <div v-if="form.channelTypes.includes('feishu')" class="ch-block">
          <div class="ch-title">飞书群机器人</div>
          <n-form-item label="Webhook">
            <n-input v-model:value="form.feishuWebhook" placeholder="https://open.feishu.cn/open-apis/bot/v2/hook/..." />
          </n-form-item>
          <n-form-item label="签名密钥">
            <n-input v-model:value="form.feishuSecret" placeholder="机器人开启「签名校验」时才需要填，否则留空" />
          </n-form-item>
        </div>

        <div v-if="form.channelTypes.includes('feishuApp')" class="ch-block">
          <div class="ch-title">飞书自建应用（应用机器人直接发文件）</div>
          <n-form-item label="App ID">
            <n-input v-model:value="form.feishuAppId" placeholder="开放平台「凭证与基础信息」里的 App ID" />
          </n-form-item>
          <n-form-item label="App Secret">
            <n-input v-model:value="form.feishuAppSecret" type="password" show-password-on="click" placeholder="开放平台「凭证与基础信息」里的 App Secret" />
          </n-form-item>
          <n-form-item label="群 chat_id">
            <n-input v-model:value="form.feishuChatId" placeholder="oc_ 开头的群 ID，需先把应用机器人拉进该群" />
          </n-form-item>
        </div>

        <div v-if="form.channelTypes.includes('dingtalk')" class="ch-block">
          <div class="ch-title">钉钉群机器人</div>
          <n-form-item label="Webhook">
            <n-input v-model:value="form.dingtalkWebhook" placeholder="https://oapi.dingtalk.com/robot/send?access_token=..." />
          </n-form-item>
          <n-form-item label="加签密钥">
            <n-input v-model:value="form.dingtalkSecret" placeholder="安全设置选「加签」时填 SEC 开头的密钥，否则留空" />
          </n-form-item>
        </div>

        <div v-if="form.channelTypes.includes('email')" class="ch-block">
          <div class="ch-title">邮件</div>
          <n-form-item label="收件人">
            <n-input v-model:value="form.emails" placeholder="多个用逗号分隔：a@x.com,b@x.com" />
          </n-form-item>
        </div>

        <n-form-item label="启用">
          <n-switch v-model:value="form.isActive" />
        </n-form-item>
      </n-form>

      <template #footer>
        <div style="display: flex; justify-content: flex-end; gap: 8px">
          <n-button @click="showEdit = false">取消</n-button>
          <n-button type="primary" :loading="saving" @click="save">保存</n-button>
        </div>
      </template>
    </n-modal>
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

.freq-row {
  display: flex;
  align-items: center;
  gap: 8px;
  margin-top: 8px;
  flex-wrap: wrap;
  font-size: 12.5px;
  opacity: 0.85;
}

.cron-hint {
  margin-top: 6px;
  font-size: 12px;
  opacity: 0.6;
}

.ch-block {
  margin-bottom: 2px;
}

.ch-title {
  padding-left: 110px;
  margin: 2px 0 6px;
  font-size: 12px;
  font-weight: 600;
  opacity: 0.45;
}

.ph-row {
  display: flex;
  align-items: center;
  gap: 6px;
  flex-wrap: wrap;
  margin-top: 8px;
  font-size: 12px;
}

.ph-label {
  opacity: 0.6;
}

.ph-tag {
  cursor: pointer;
  font-family: ui-monospace, SFMono-Regular, Menlo, Consolas, monospace;
}

.cron-hint code,
.page-desc code {
  background: rgba(128, 140, 165, 0.15);
  padding: 1px 4px;
  border-radius: 3px;
}

.mono {
  font-family: ui-monospace, SFMono-Regular, Menlo, Consolas, monospace;
}
</style>
