<script setup lang="ts">
import { ref } from 'vue'
import { useRouter } from 'vue-router'
import { NInput, NButton, NForm, NFormItem, NIcon, useMessage } from 'naive-ui'
import { PersonOutline, LockClosedOutline, LayersOutline, FlashOutline, ShieldCheckmarkOutline } from '@vicons/ionicons5'
import { useAuthStore } from '@/stores/auth'

const auth = useAuthStore()
const router = useRouter()
const message = useMessage()

const form = ref({ email: 'admin@system.local', password: 'admin123' })
const loading = ref(false)
const emailRef = ref<InstanceType<typeof NForm> | null>(null)

const rules = {
  email: [{ required: true, message: '请输入邮箱', trigger: ['input', 'blur'] }],
  password: [{ required: true, message: '请输入密码', trigger: ['input', 'blur'] }]
}

async function handleLogin() {
  if (!form.value.email || !form.value.password) {
    message.warning('请输入邮箱和密码')
    return
  }
  loading.value = true
  try {
    await auth.login(form.value.email, form.value.password)
    message.success('登录成功')
    router.push('/dashboard')
  } catch (e: any) {
    message.error(e.message || '登录失败')
  } finally {
    loading.value = false
  }
}

const features = [
  { icon: LayersOutline, title: '多数据源统一接入', desc: 'MySQL / PostgreSQL / SQL Server / Oracle / 达梦 / 金仓' },
  { icon: FlashOutline, title: 'AI 生成报表', desc: '自然语言描述即可生成 SQL 与模板，内置 MCP 供外部 Agent 调用' },
  { icon: ShieldCheckmarkOutline, title: '租户级隔离', desc: '行级 tenant_id 隔离，四种角色权限精细控制' }
]
</script>

<template>
  <div class="login-page">
    <div class="brand-side">
      <div class="brand-inner">
        <div class="logo-row">
          <div class="logo-mark">DR</div>
          <div>
            <div class="logo-title">Dynamic Report</div>
            <div class="logo-sub">动态通用报表平台</div>
          </div>
        </div>

        <h1 class="hero-title">
          让数据<br />
          <span class="grad">自己开口说话</span>
        </h1>
        <p class="hero-desc">
          连接任意业务库，拖拽写 SQL，一键导出专业 Excel。
          内置 AI 与 MCP，让报表从需求到交付只需几分钟。
        </p>

        <div class="feature-list">
          <div v-for="f in features" :key="f.title" class="feature-item">
            <div class="feature-icon">
              <n-icon :component="f.icon" :size="18" />
            </div>
            <div>
              <div class="feature-title">{{ f.title }}</div>
              <div class="feature-desc">{{ f.desc }}</div>
            </div>
          </div>
        </div>
      </div>
      <div class="glow glow-1"></div>
      <div class="glow glow-2"></div>
    </div>

    <div class="form-side">
      <div class="form-card">
        <div class="form-head">
          <h2>欢迎回来</h2>
          <p>登录以继续使用报表平台</p>
        </div>

        <n-form ref="emailRef" :model="form" :rules="rules" size="large" @keyup.enter="handleLogin">
          <n-form-item path="email" label="邮箱">
            <n-input v-model:value="form.email" placeholder="you@company.com">
              <template #prefix>
                <n-icon :component="PersonOutline" />
              </template>
            </n-input>
          </n-form-item>

          <n-form-item path="password" label="密码">
            <n-input v-model:value="form.password" type="password" show-password-on="click" placeholder="请输入密码">
              <template #prefix>
                <n-icon :component="LockClosedOutline" />
              </template>
            </n-input>
          </n-form-item>

          <n-button type="primary" block size="large" :loading="loading" @click="handleLogin" class="login-btn">
            登 录
          </n-button>
        </n-form>

        <div class="demo-tip">
          <div class="tip-title">演示账号</div>
          <div class="tip-row"><span>平台管理员</span><code>admin@system.local / admin123</code></div>
          <div class="tip-row"><span>租户管理员</span><code>demo_admin@demo.local / demo123456</code></div>
        </div>
      </div>
    </div>
  </div>
</template>

<style scoped>
.login-page {
  display: flex;
  min-height: 100vh;
  background: #0b1020;
}

/* ---------- 左侧品牌 ---------- */
.brand-side {
  position: relative;
  flex: 1.15;
  overflow: hidden;
  background: linear-gradient(150deg, #0f1735 0%, #16204a 45%, #1b2a63 100%);
  display: flex;
  align-items: center;
  padding: 64px;
}

.brand-inner {
  position: relative;
  z-index: 2;
  max-width: 520px;
}

.logo-row {
  display: flex;
  align-items: center;
  gap: 14px;
  margin-bottom: 54px;
}

.logo-mark {
  width: 46px;
  height: 46px;
  border-radius: 13px;
  background: linear-gradient(135deg, #4b72ff, #7d4bff);
  display: flex;
  align-items: center;
  justify-content: center;
  font-weight: 800;
  font-size: 17px;
  color: #fff;
  letter-spacing: -0.03em;
  box-shadow: 0 8px 24px rgba(75, 114, 255, 0.42);
}

.logo-title {
  color: #fff;
  font-size: 17px;
  font-weight: 650;
  letter-spacing: -0.01em;
}

.logo-sub {
  color: rgba(255, 255, 255, 0.5);
  font-size: 12px;
  margin-top: 2px;
}

.hero-title {
  font-size: 46px;
  line-height: 1.18;
  font-weight: 750;
  color: #fff;
  margin: 0 0 20px;
  letter-spacing: -0.03em;
}

.grad {
  background: linear-gradient(100deg, #6f96ff 0%, #a97bff 55%, #62d0ff 100%);
  -webkit-background-clip: text;
  background-clip: text;
  -webkit-text-fill-color: transparent;
}

.hero-desc {
  color: rgba(255, 255, 255, 0.62);
  font-size: 15px;
  line-height: 1.75;
  margin: 0 0 46px;
  max-width: 460px;
}

.feature-list {
  display: flex;
  flex-direction: column;
  gap: 22px;
}

.feature-item {
  display: flex;
  gap: 14px;
  align-items: flex-start;
}

.feature-icon {
  width: 38px;
  height: 38px;
  flex: none;
  border-radius: 10px;
  background: rgba(255, 255, 255, 0.07);
  border: 1px solid rgba(255, 255, 255, 0.1);
  display: flex;
  align-items: center;
  justify-content: center;
  color: #8fb0ff;
}

.feature-title {
  color: #fff;
  font-size: 14px;
  font-weight: 600;
  margin-bottom: 3px;
}

.feature-desc {
  color: rgba(255, 255, 255, 0.45);
  font-size: 12.5px;
  line-height: 1.6;
}

.glow {
  position: absolute;
  border-radius: 50%;
  filter: blur(90px);
  opacity: 0.5;
  pointer-events: none;
}

.glow-1 {
  width: 420px;
  height: 420px;
  background: #2f5cff;
  top: -120px;
  right: -100px;
}

.glow-2 {
  width: 360px;
  height: 360px;
  background: #7d4bff;
  bottom: -140px;
  left: -80px;
  opacity: 0.35;
}

/* ---------- 右侧表单 ---------- */
.form-side {
  width: 520px;
  flex: none;
  display: flex;
  align-items: center;
  justify-content: center;
  padding: 40px;
  background: #fff;
}

.form-card {
  width: 100%;
  max-width: 372px;
}

.form-head {
  margin-bottom: 28px;
}

.form-head h2 {
  font-size: 26px;
  font-weight: 700;
  margin: 0 0 8px;
  letter-spacing: -0.02em;
}

.form-head p {
  color: #8890a4;
  font-size: 13.5px;
  margin: 0;
}

.login-btn {
  margin-top: 6px;
  height: 44px;
  font-size: 15px;
  letter-spacing: 0.08em;
  box-shadow: 0 8px 22px rgba(47, 92, 255, 0.3);
}

.demo-tip {
  margin-top: 30px;
  padding: 14px 16px;
  border-radius: 10px;
  background: #f6f8fc;
  border: 1px solid #e8ecf5;
}

.tip-title {
  font-size: 11.5px;
  font-weight: 600;
  color: #8890a4;
  letter-spacing: 0.06em;
  margin-bottom: 9px;
}

.tip-row {
  display: flex;
  justify-content: space-between;
  gap: 10px;
  font-size: 12px;
  padding: 3px 0;
}

.tip-row span {
  color: #6b7280;
}

.tip-row code {
  color: #2f5cff;
  font-family: 'JetBrains Mono', Consolas, monospace;
  font-size: 11.5px;
}

@media (max-width: 980px) {
  .brand-side {
    display: none;
  }
  .form-side {
    width: 100%;
  }
}
</style>
