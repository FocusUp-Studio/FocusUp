<script setup lang="ts">
defineOptions({ name: 'AppLoading' })
</script>

<template>
  <div
    class="flex justify-center items-center min-h-[100vh] w-full max-w-[80rem] mx-auto px-4 sm:px-6 lg:px-8"
  >
    <div
      class="flex flex-col justify-center items-center gap-3 text-[var(--text-color-light)] text-sm"
    >
      <div
        class="animate-spin w-12 h-12 bg-transparent rounded-full border-3 border-[var(--border-color)] border-t-[var(--primary-color)]"
      ></div>
      <span>Wird geladen ...</span>
    </div>
  </div>
</template>
