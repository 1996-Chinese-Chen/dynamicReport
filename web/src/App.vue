<script setup lang="ts">
import { NConfigProvider, NMessageProvider, NDialogProvider, NNotificationProvider, NLoadingBarProvider, zhCN, dateZhCN, darkTheme } from 'naive-ui'
import { computed } from 'vue'
import { useAuthStore } from '@/stores/auth'

const auth = useAuthStore()
const theme = computed(() => (auth.dark ? darkTheme : null))

const themeOverrides = {
  common: {
    primaryColor: '#2F5CFF',
    primaryColorHover: '#4B72FF',
    primaryColorPressed: '#1E45D6',
    primaryColorSuppl: '#2F5CFF',
    borderRadius: '8px',
    borderRadiusSmall: '6px'
  },
  Button: { fontWeight: '500' },
  Card: { borderRadius: '12px' }
}
</script>

<template>
  <n-config-provider :locale="zhCN" :date-locale="dateZhCN" :theme="theme" :theme-overrides="themeOverrides">
    <n-loading-bar-provider>
      <n-message-provider>
        <n-dialog-provider>
          <n-notification-provider>
            <router-view />
          </n-notification-provider>
        </n-dialog-provider>
      </n-message-provider>
    </n-loading-bar-provider>
  </n-config-provider>
</template>
