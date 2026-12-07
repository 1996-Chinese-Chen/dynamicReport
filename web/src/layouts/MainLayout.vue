<script setup lang="ts">
import { computed, h, ref, onMounted } from 'vue'
import { useRoute, useRouter } from 'vue-router'
import {
  NLayout, NLayoutSider, NLayoutHeader, NLayoutContent, NMenu, NIcon,
  NAvatar, NDropdown, NButton, NTooltip, NBreadcrumb, NBreadcrumbItem, NTag,
  NSelect, NSpin
} from 'naive-ui'
import type { MenuOption } from 'naive-ui'
import {
  GridOutline, ServerOutline, DocumentTextOutline, PlayCircleOutline,
  SparklesOutline, GitNetworkOutline, PeopleOutline, TimeOutline,
  BusinessOutline, MoonOutline, SunnyOutline, LogOutOutline, PersonOutline,
  KeyOutline, FlaskOutline, StatsChartOutline
} from '@vicons/ionicons5'
import { useAuthStore } from '@/stores/auth'
import { api, ROLE_NAMES, type PagedResponse } from '@/api'
import AiQuickCreate from '@/components/AiQuickCreate.vue'

const auth = useAuthStore()
const router = useRouter()
const route = useRoute()
const collapsed = ref(false)

function renderIcon(icon: any) {
  return () => h(NIcon, null, { default: () => h(icon) })
}

const menuOptions = computed<MenuOption[]>(() => {
  const items: MenuOption[] = [
    { label: '工作台', key: 'dashboard', icon: renderIcon(GridOutline) },
    { label: '数据源', key: 'datasources', icon: renderIcon(ServerOutline) },
    { label: '报表模板', key: 'templates', icon: renderIcon(DocumentTextOutline) },
    { label: '运行报表', key: 'run', icon: renderIcon(PlayCircleOutline) },
    { label: 'AI 配置', key: 'ai', icon: renderIcon(SparklesOutline) },
    { label: 'MCP 集成', key: 'mcp', icon: renderIcon(GitNetworkOutline) },
    { label: 'API 密钥', key: 'api-keys', icon: renderIcon(KeyOutline) },
    { label: 'API Key 测试', key: 'api-key-test', icon: renderIcon(FlaskOutline) },
    { label: '定时推送', key: 'schedules', icon: renderIcon(TimeOutline) },
    { label: '执行日志', key: 'logs', icon: renderIcon(TimeOutline) },
    { label: '报表审计', key: 'audit', icon: renderIcon(StatsChartOutline) }
  ]
  if (auth.canManage) {
    items.splice(2, 0, { label: '成员管理', key: 'users', icon: renderIcon(PeopleOutline) })
  }
  if (auth.isSuperAdmin) {
    items.splice(1, 0, { label: '租户管理', key: 'tenants', icon: renderIcon(BusinessOutline) })
  }
  return items
})

const activeKey = computed(() => {
  if (route.name === 'template-editor') return 'templates'
  return (route.name as string) || 'dashboard'
})

// ===== 平台超管的租户切换 =====
// 超管账号本身不隶属任何租户，而数据源/模板/AI/MCP/日志都需要租户上下文，
// 因此在顶栏提供一个租户选择器，选中后由请求头 X-Tenant-Id 带到后端。
const tenants = ref<{ id: number; name: string; code: string }[]>([])
const tenantOptions = computed(() =>
  tenants.value.map((t) => ({ label: `${t.name} (${t.code})`, value: t.id })))
const currentTenantName = computed(() =>
  tenants.value.find((t) => t.id === auth.tenantId)?.name || '')
const ready = ref(!auth.isSuperAdmin)

async function loadTenants() {
  try {
    const res = await api.get<PagedResponse<any>>('/tenants', { pageIndex: 1, pageSize: 200 })
    tenants.value = res.items
      .filter((t: any) => t.isActive)
      .map((t: any) => ({ id: t.id, name: t.name, code: t.code }))
    // 之前选中的租户已失效（或首次登录）时回落到第一个可用租户
    if (!tenants.value.some((t) => t.id === auth.tenantId)) {
      auth.setTenantId(tenants.value[0]?.id ?? null)
    }
  } catch {
    /* 拉取失败时不阻塞页面，具体页面会提示需要租户上下文 */
  } finally {
    ready.value = true
  }
}

onMounted(() => {
  if (auth.isSuperAdmin) loadTenants()
})

function onTenantChange(v: number) {
  auth.setTenantId(v)
}

function onMenuSelect(key: string) {
  router.push({ name: key })
}

const userOptions = [
  { label: '个人信息', key: 'profile', icon: () => h(NIcon, null, { default: () => h(PersonOutline) }) },
  { type: 'divider' as const, key: 'd1' },
  { label: '退出登录', key: 'logout', icon: () => h(NIcon, null, { default: () => h(LogOutOutline) }) }
]

function onUserSelect(key: string) {
  if (key === 'logout') {
    auth.logout()
    router.push('/login')
  }
}

const pageTitle = computed(() => (route.meta.title as string) || '')
</script>

<template>
  <n-layout has-sider class="app-root">
    <n-layout-sider
      bordered
      collapse-mode="width"
      :collapsed-width="64"
      :width="224"
      :collapsed="collapsed"
      show-trigger
      @collapse="collapsed = true"
      @expand="collapsed = false"
      class="sider"
    >
      <div class="brand" :class="{ mini: collapsed }">
        <div class="brand-mark">DR</div>
        <div v-if="!collapsed" class="brand-text">
          <div class="brand-name">Dynamic Report</div>
          <div class="brand-tag">
            {{ auth.isSuperAdmin ? (currentTenantName || '平台管理') : (auth.user?.tenantName || '') }}
          </div>
        </div>
      </div>

      <n-menu
        :value="activeKey"
        :options="menuOptions"
        :collapsed="collapsed"
        :collapsed-width="64"
        :collapsed-icon-size="20"
        :indent="18"
        @update:value="onMenuSelect"
      />
    </n-layout-sider>

    <n-layout>
      <n-layout-header bordered class="header">
        <div class="header-left">
          <n-breadcrumb>
            <n-breadcrumb-item>首页</n-breadcrumb-item>
            <n-breadcrumb-item>{{ pageTitle }}</n-breadcrumb-item>
          </n-breadcrumb>
        </div>

        <div class="header-right">
          <n-select
            v-if="auth.isSuperAdmin"
            :value="auth.tenantId"
            :options="tenantOptions"
            size="small"
            placeholder="选择租户"
            style="width: 210px"
            @update:value="onTenantChange"
          />

          <n-tag v-if="auth.user" size="small" :bordered="false" type="info" round>
            {{ ROLE_NAMES[auth.user.role] || '用户' }}
          </n-tag>

          <n-tooltip trigger="hover">
            <template #trigger>
              <n-button quaternary circle @click="auth.toggleDark()">
                <template #icon>
                  <n-icon :component="auth.dark ? SunnyOutline : MoonOutline" />
                </template>
              </n-button>
            </template>
            {{ auth.dark ? '切换到浅色' : '切换到深色' }}
          </n-tooltip>

          <n-dropdown :options="userOptions" trigger="click" @select="onUserSelect">
            <div class="user-chip">
              <n-avatar round size="small" color="#2F5CFF">
                {{ (auth.user?.displayName || auth.user?.username || 'U').slice(0, 1).toUpperCase() }}
              </n-avatar>
              <span class="user-name">{{ auth.user?.displayName || auth.user?.username }}</span>
            </div>
          </n-dropdown>
        </div>
      </n-layout-header>

      <n-layout-content class="content" :native-scrollbar="false">
        <div v-if="!ready" class="page-loading">
          <n-spin size="large" />
        </div>
        <router-view v-else v-slot="{ Component }">
          <transition name="fade-slide" mode="out-in">
            <component :is="Component" :key="auth.tenantId ?? 0" />
          </transition>
        </router-view>
      </n-layout-content>
    </n-layout>
  </n-layout>

  <ai-quick-create />
</template>

<style scoped>
.app-root {
  height: 100vh;
}

.sider {
  background: var(--n-color);
}

.brand {
  display: flex;
  align-items: center;
  gap: 11px;
  padding: 18px 18px 16px;
  border-bottom: 1px solid rgba(128, 140, 165, 0.14);
  margin-bottom: 6px;
}

.brand.mini {
  justify-content: center;
  padding: 18px 0 16px;
}

.brand-mark {
  width: 34px;
  height: 34px;
  flex: none;
  border-radius: 9px;
  background: linear-gradient(135deg, #2f5cff, #7d4bff);
  color: #fff;
  font-weight: 800;
  font-size: 13px;
  display: flex;
  align-items: center;
  justify-content: center;
  letter-spacing: -0.03em;
  box-shadow: 0 4px 12px rgba(47, 92, 255, 0.32);
}

.brand-name {
  font-size: 13.5px;
  font-weight: 650;
  letter-spacing: -0.01em;
  line-height: 1.2;
}

.brand-tag {
  font-size: 11px;
  opacity: 0.5;
  margin-top: 2px;
}

.header {
  height: 58px;
  display: flex;
  align-items: center;
  justify-content: space-between;
  padding: 0 22px;
}

.header-right {
  display: flex;
  align-items: center;
  gap: 12px;
}

.user-chip {
  display: flex;
  align-items: center;
  gap: 8px;
  cursor: pointer;
  padding: 4px 8px 4px 4px;
  border-radius: 20px;
  transition: background 0.18s;
}

.user-chip:hover {
  background: rgba(128, 140, 165, 0.12);
}

.user-name {
  font-size: 13px;
  font-weight: 500;
  max-width: 130px;
  overflow: hidden;
  text-overflow: ellipsis;
  white-space: nowrap;
}

.content {
  height: calc(100vh - 58px);
  overflow: auto;
}

.page-loading {
  height: 100%;
  display: flex;
  align-items: center;
  justify-content: center;
}

.fade-slide-enter-active,
.fade-slide-leave-active {
  transition: opacity 0.2s ease, transform 0.2s ease;
}

.fade-slide-enter-from {
  opacity: 0;
  transform: translateY(8px);
}

.fade-slide-leave-to {
  opacity: 0;
  transform: translateY(-6px);
}
</style>
