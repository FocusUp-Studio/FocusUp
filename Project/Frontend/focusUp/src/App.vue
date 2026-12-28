<script setup lang="ts">
import { watch } from 'vue'
import { useAuthStore } from '@/stores/authStore'
import router from '@/router'

const auth = useAuthStore()
watch(
  () => auth.isAuth,
  (authenticated) => {
    if (!authenticated && router.currentRoute.value.meta.requiresAuth) {
      void router.replace('/login')
    }
  },
)
</script>

<template>
  <RouterView></RouterView>
</template>

<style scoped></style>
