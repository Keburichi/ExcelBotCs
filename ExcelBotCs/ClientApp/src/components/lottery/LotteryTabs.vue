<script setup lang="ts">
import type { Tab } from '@/components/TabNavigation.vue'
import { computed } from 'vue'
import TabNavigation from '@/components/TabNavigation.vue'
import { useAuth } from '@/composables/useAuth'

// The Admin link only appears for admins; the page it opens lives at /lottery/admin (#114) and the router guard keeps
// members out even if they type the URL.
const { isAdmin } = useAuth()

const tabs = computed<Tab[]>(() => {
  const base: Tab[] = [
    { name: 'Play', path: '/lottery' },
    { name: 'History', path: '/lottery/history' },
  ]

  if (isAdmin.value)
    base.push({ name: 'Admin', path: '/lottery/admin' })

  return base
})
</script>

<template>
  <TabNavigation :tabs="tabs" />
</template>
