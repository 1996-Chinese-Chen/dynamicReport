import { defineStore } from 'pinia'
import { ref, computed } from 'vue'
import { api, type LoginResult } from '@/api'

export interface CurrentUser {
  id: number
  username: string
  email: string
  displayName?: string
  role: number
  tenantId?: number
  tenantCode?: string
  tenantName?: string
}

export const useAuthStore = defineStore('auth', () => {
  const token = ref<string>(localStorage.getItem('dr_token') || '')
  const user = ref<CurrentUser | null>(JSON.parse(localStorage.getItem('dr_user') || 'null'))
  const dark = ref<boolean>(localStorage.getItem('dr_dark') === '1')
  // 平台超管当前正在查看的租户（普通用户始终为自身租户，不使用该值）
  const tenantId = ref<number | null>(Number(localStorage.getItem('dr_tenant_id')) || null)

  const isLoggedIn = computed(() => !!token.value)
  const isSuperAdmin = computed(() => user.value?.role === 0)
  const isTenantAdmin = computed(() => user.value?.role === 1)
  const canManage = computed(() => user.value?.role === 0 || user.value?.role === 1)

  function setTenantId(id: number | null) {
    tenantId.value = id
    if (id) localStorage.setItem('dr_tenant_id', String(id))
    else localStorage.removeItem('dr_tenant_id')
  }

  async function login(email: string, password: string) {
    const res = await api.post<LoginResult>('/auth/login', { email, password })
    token.value = res.token
    user.value = res.user as CurrentUser
    localStorage.setItem('dr_token', res.token)
    localStorage.setItem('dr_user', JSON.stringify(res.user))
    // 租户用户不需要租户切换，清掉可能残留的超管选择
    if (res.user.role !== 0) setTenantId(null)
    return res
  }

  function logout() {
    token.value = ''
    user.value = null
    tenantId.value = null
    localStorage.removeItem('dr_token')
    localStorage.removeItem('dr_user')
    localStorage.removeItem('dr_tenant_id')
  }

  function toggleDark() {
    dark.value = !dark.value
    localStorage.setItem('dr_dark', dark.value ? '1' : '0')
  }

  return {
    token, user, dark, tenantId,
    isLoggedIn, isSuperAdmin, isTenantAdmin, canManage,
    login, logout, toggleDark, setTenantId
  }
})
