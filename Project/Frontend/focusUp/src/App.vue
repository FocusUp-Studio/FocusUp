<script setup lang="ts">
import { watch } from 'vue'
import { useAuthStore } from '@/stores/authStore'
import router from '@/router'

const auth = useAuthStore()
watch(
  () => auth.isAuth,
  async (authenticated) => {
    if (!authenticated && router.currentRoute.value.meta.requiresAuth) {
      await router.replace('/login')
    }
  },
)
</script>

<template>
  <RouterView></RouterView>
</template>
