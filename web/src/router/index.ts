import { createRouter, createWebHashHistory } from 'vue-router'
import { useAuthStore } from '@/stores/auth'

const router = createRouter({
  history: createWebHashHistory(),
  routes: [
    {
      path: '/login',
      name: 'login',
      component: () => import('@/views/LoginView.vue'),
      meta: { public: true }
    },
    {
      // 报表分享链接：无需登录，凭 token 访问
      path: '/share/:token',
      name: 'share',
      component: () => import('@/views/ShareView.vue'),
      meta: { public: true }
    },
    {
      path: '/',
      component: () => import('@/layouts/MainLayout.vue'),
      children: [
        { path: '', redirect: '/dashboard' },
        { path: 'dashboard', name: 'dashboard', component: () => import('@/views/DashboardView.vue'), meta: { title: '工作台' } },
        { path: 'tenants', name: 'tenants', component: () => import('@/views/TenantsView.vue'), meta: { title: '租户管理', superOnly: true } },
        { path: 'datasources', name: 'datasources', component: () => import('@/views/DataSourcesView.vue'), meta: { title: '数据源' } },
        { path: 'templates', name: 'templates', component: () => import('@/views/TemplatesView.vue'), meta: { title: '报表模板' } },
        { path: 'templates/:id', name: 'template-editor', component: () => import('@/views/TemplateEditorView.vue'), meta: { title: '模板编辑' } },
        { path: 'run', name: 'run', component: () => import('@/views/ReportRunView.vue'), meta: { title: '运行报表' } },
        { path: 'ai', name: 'ai', component: () => import('@/views/AiProvidersView.vue'), meta: { title: 'AI 配置' } },
        { path: 'mcp', name: 'mcp', component: () => import('@/views/McpServersView.vue'), meta: { title: 'MCP 集成' } },
        { path: 'api-keys', name: 'api-keys', component: () => import('@/views/ApiKeysView.vue'), meta: { title: 'API 密钥' } },
        { path: 'api-key-test', name: 'api-key-test', component: () => import('@/views/ApiKeyTestView.vue'), meta: { title: 'API Key 测试' } },
        { path: 'schedules', name: 'schedules', component: () => import('@/views/ReportSchedulesView.vue'), meta: { title: '定时推送' } },
        { path: 'users', name: 'users', component: () => import('@/views/UsersView.vue'), meta: { title: '成员管理' } },
        { path: 'logs', name: 'logs', component: () => import('@/views/LogsView.vue'), meta: { title: '执行日志' } },
        { path: 'audit', name: 'audit', component: () => import('@/views/ReportAuditView.vue'), meta: { title: '报表审计' } }
      ]
    },
    { path: '/:pathMatch(.*)*', redirect: '/dashboard' }
  ]
})

router.beforeEach((to) => {
  const auth = useAuthStore()
  if (!to.meta.public && !auth.isLoggedIn) return { name: 'login' }
  if (to.meta.superOnly && !auth.isSuperAdmin) return { name: 'dashboard' }
  if (to.name === 'login' && auth.isLoggedIn) return { name: 'dashboard' }
  return true
})

export default router
