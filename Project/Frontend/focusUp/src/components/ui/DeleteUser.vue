<script lang="ts" setup>
import PopUpWindow from '@/components/ui/PopUpWindow.vue'

const props = defineProps<{
  isShown: boolean
  error?: string | null
}>()

const emit = defineEmits<{
  (e: 'cancel'): void
  (e: 'confirm'): void
}>()

function cancel() {
  emit('cancel')
}

function confirm() {
  emit('confirm')
}
</script>

<template>
  <PopUpWindow
    :style="props.isShown ? '' : 'display: none'"
    @cancel="cancel"
    title="Willst du deinen Account wirklich löschen?"
  >
    <p v-if="props.error" role="alert" class="mt-4 text-sm text-[var(--error-color)]">
      {{ props.error }}
    </p>
    <div class="w-full flex justify-center items-center my-6">
      <button
        @click="confirm"
        class="scale-animation-sm hover:bg-transparent transition duration-100 cursor-pointer px-4 py-2 bg-[color-mix(in_srgb,var(--error-color)_12%,var(--surface-color))] border border-[var(--error-color)] text-[var(--error-color)] rounded-lg"
      >
        Endgültig Löschen
      </button>
    </div>
  </PopUpWindow>
</template>
