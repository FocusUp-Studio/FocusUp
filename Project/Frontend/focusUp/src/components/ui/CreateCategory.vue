<script lang="ts" setup>
import PopUpWindow from '@/components/ui/PopUpWindow.vue'
import { ref, useId } from 'vue'
import type { CreateCategoryType } from '@/types/createCategoryType.ts'

const props = defineProps<{
  isShown: boolean
}>()

const emit = defineEmits<{
  (e: 'submit', category: CreateCategoryType): void
  (e: 'cancel'): void
}>()

function cancel() {
  emit('cancel')
}

const chosenColor = ref<string>()
const fieldId = useId()

const name = ref<string>()

const ownChosenColor = ref<string>()
function submit() {
  if (chosenColor.value == null) {
    return
  }

  if (name.value == null) {
    return
  }

  const category: CreateCategoryType = {
    name: name.value,
    color: chosenColor.value,
  }

  emit('submit', category)
}

const colors = [
  '#efb7b0',
  '#f1d39f',
  '#f0e17f',
  '#e9eb66',
  '#bff07a',
  '#9fe5be',
  '#8fdcc4',
  '#a7d8f0',
  '#96cbf0',
  '#8dbef0',
  '#b3b0f3',
  '#c4b0f0',
  '#d5acef',
  '#e6a3ea',
  '#e8a7c8',
  '#edb3b8',
]
</script>

<template>
  <PopUpWindow
    title="Erstelle eine neue Kategorie"
    @cancel="cancel"
    :style="props.isShown ? '' : 'display: none'"
  >
    <!-- Inputs-->
    <form @submit.prevent="submit" class="w-full flex flex-col gap-4 sm:gap-5 mt-4 sm:mt-6">
      <div class="flex items-start justify-center flex-col gap-1.5">
        <label class="text-sm font-semibold ml-0.5" :for="`${fieldId}-name`">Name *</label>
        <input
          required
          v-model="name"
          class="input-hover w-full px-4 py-3 border border-[var(--border-color)] rounded-lg outline-[var(--primary-color)] text-sm sm:text-base"
          :id="`${fieldId}-name`"
          type="text"
          placeholder="zb. Hobby, Arbeit, Fitness, Lernen ..."
        />
      </div>

      <div class="flex items-start justify-center flex-col gap-1.5">
        <span :id="`${fieldId}-colors`" class="text-sm font-semibold ml-0.5">Farbe *</span>

        <div
          role="group"
          :aria-labelledby="`${fieldId}-colors`"
          class="grid grid-cols-4 xs:grid-cols-5 sm:grid-cols-8 md:grid-cols-10 gap-1.5 w-full"
        >
          <button
            type="button"
            :aria-label="`Farbe ${color}`"
            :aria-pressed="chosenColor === color"
            @click="chosenColor = color"
            :class="chosenColor === color ? 'category-active' : ''"
            v-for="color in colors"
            :key="color"
            :style="{ backgroundColor: color }"
            class="scale-animation-lg cursor-pointer border-2 border-transparent bg-[var(--primary-color)] rounded-lg w-full aspect-square min-h-[36px] max-h-[40px]"
          >
            <div
              v-if="chosenColor === color"
              class="w-full h-full flex justify-center items-center text-[var(--text-color-white)] text-sm"
            >
              <i class="fa-solid fa-check"></i>
            </div>
          </button>
        </div>
      </div>

      <div class="flex items-start justify-center flex-col gap-1.5">
        <label class="text-sm font-semibold ml-0.5" :for="`${fieldId}-custom-color`"
          >oder eigene Farbe</label
        >
        <input
          v-model="ownChosenColor"
          @change="chosenColor = ownChosenColor"
          class="input-hover h-[44px] sm:h-[50px] cursor-pointer w-full px-4 py-3 border border-[var(--border-color)] rounded-lg outline-[var(--primary-color)]"
          :id="`${fieldId}-custom-color`"
          type="color"
          placeholder="zb. Hobby, Arbeit, Fitness, Lernen ..."
        />
      </div>

      <div class="h-0.5 bg-[var(--hover-light-color)] w-full"></div>

      <!-- submit & cancel-->
      <div
        class="w-full flex flex-col-reverse sm:flex-row justify-end items-stretch sm:items-center gap-2 sm:gap-3"
      >
        <button
          type="button"
          @click="cancel"
          class="w-full sm:w-auto hover:border-[var(--primary-color)] hover:text-[var(--primary-color)] transition duration-75 cursor-pointer px-4 py-2 bg-transparent border border-[var(--border-color)] rounded-lg text-[var(--text-color-light)] font-semibold text-sm sm:text-base"
        >
          Cancel
        </button>
        <button
          type="submit"
          class="w-full sm:w-auto scale-animation-sm cursor-pointer px-4 py-2 bg-linear-to-r from-[var(--primary-color)] to-[var(--secondary-color)] border rounded-lg text-[var(--text-color-white)] font-semibold text-sm sm:text-base"
        >
          Kategorie erstellen
        </button>
      </div>
    </form>
  </PopUpWindow>
</template>

<style scoped>
input {
  background-color: var(--surface-color);
  color: var(--text-color);
}

.category-active {
  border-color: var(--text-color);
  transform: scale(1.05);
}
</style>
