<script setup lang="ts">
import { computed } from 'vue'
import { parseBadgeIcon } from '@/utils/badgeIcon'

const props = defineProps<{ markup: string }>()
const icon = computed(() => parseBadgeIcon(props.markup))
</script>

<template>
  <svg
    v-if="icon"
    xmlns="http://www.w3.org/2000/svg"
    :viewBox="icon.viewBox"
    class="w-full h-full"
    aria-hidden="true"
  >
    <path v-for="(path, index) in icon.paths" :key="index" :d="path" fill="currentColor" />
  </svg>
</template>
