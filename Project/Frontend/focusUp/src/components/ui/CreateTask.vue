<script lang="ts" setup>
import type { CreateTaskType } from '@/types/createTaskType.ts'
import { computed, onMounted, ref, useId } from 'vue'
import { useCategoryStore } from '@/stores/categoryStore.ts'
import PopUpWindow from '@/components/ui/PopUpWindow.vue'

const props = defineProps<{
  isShown: boolean
  onSubmit: (task: CreateTaskType) => Promise<boolean>
}>()

const emit = defineEmits<(e: 'cancel') => void>()

const fieldId = useId()

const title = ref<string>('')
const description = ref<string>('')
const difficulty = ref<number | null>(null)
const duration = ref<number | null>(null)
const categoryId = ref<number | null>(null)
const dueDate = ref<string | null | undefined>(null)

const error = ref<string | null>(null)
const submitting = ref(false)
async function submit() {
  if (submitting.value) return
  if (difficulty.value === null) {
    error.value = 'Schwierigkeit nicht festgelegt.'
    return
  }

  if (duration.value === null) {
    error.value = 'Dauer ist leer.'
    return
  }

  const diffRecord: Record<number, string> = {
    1: 'Easy',
    2: 'Medium',
    3: 'Hard',
  }

  const diff = diffRecord[difficulty.value]
  if (diff === null || diff === undefined) return

  const task: CreateTaskType = {
    title: title.value,
    description: description.value,
    difficulty: diff,
    durationMin: duration.value,
    categoryId: categoryId.value ?? undefined,
    dueDate: dueDate.value ?? undefined,
  }

  submitting.value = true
  try {
    const success = await props.onSubmit(task)
    error.value = success ? null : 'Die Task konnte nicht gespeichert werden.'
    if (success) {
      title.value = ''
      description.value = ''
      difficulty.value = null
      duration.value = null
      categoryId.value = null
      dueDate.value = undefined
    }
  } catch {
    error.value = 'Die Task konnte nicht gespeichert werden.'
  } finally {
    submitting.value = false
  }
}

function cancel() {
  emit('cancel')
}

function setDifficulty(diff: number) {
  difficulty.value = diff
}

const categoryStore = useCategoryStore()
const categoryData = computed(() => categoryStore.categoriesData)

onMounted(async () => {
  await categoryStore.getAllCategories()
})
</script>

<template>
  <PopUpWindow
    @cancel="cancel"
    :style="props.isShown ? '' : 'display: none'"
    title="Erstelle eine neue Task"
  >
    <!-- Inputs-->
    <div class="mx-auto w-full max-w-[34rem]">
      <form @submit.prevent="submit" class="w-full flex flex-col gap-3 sm:gap-4 mt-3 sm:mt-5">
        <div class="flex items-start justify-center flex-col gap-1.5">
          <label class="text-sm font-semibold ml-0.5" :for="`${fieldId}-title`">Task Titel *</label>
          <input
            required
            v-model="title"
            class="input-hover w-full px-3 py-1 border border-[var(--border-color)] rounded-lg outline-[var(--primary-color)] text-sm sm:text-base"
            :id="`${fieldId}-title`"
            type="text"
            placeholder="Was musst du als nächstes machen?"
          />
        </div>

        <div class="flex items-start justify-center flex-col gap-1.5">
          <label class="text-sm font-semibold ml-0.5" :for="`${fieldId}-description`"
            >Beschreibung</label
          >
          <textarea
            v-model="description"
            class="input-hover w-full px-3 py-1 border border-[var(--border-color)] rounded-lg outline-[var(--primary-color)] h-[80px] sm:h-[100px] text-sm sm:text-base resize-none"
            :id="`${fieldId}-description`"
            placeholder="Füge details oder notizen hinzu ..."
          ></textarea>
        </div>

        <div class="flex flex-col sm:flex-row items-start justify-center gap-3 w-full">
          <div class="flex items-start justify-center flex-col gap-1.5 w-full h-full">
            <span class="text-sm font-semibold ml-0.5">Schwierigkeit *</span>
            <div class="grid grid-cols-3 items-start justify-center gap-1.5 w-full">
              <button
                type="button"
                @click="setDifficulty(1)"
                :class="difficulty === 1 ? 'active-easy' : 'inactive'"
                class="input-hover w-full cursor-pointer px-2 sm:px-3 py-2 border border-[var(--border-color)] text-[var(--text-color-light)] text-xs sm:text-sm font-semibold rounded-lg"
              >
                Easy
              </button>
              <button
                type="button"
                @click="setDifficulty(2)"
                :class="difficulty === 2 ? 'active-medium' : 'inactive'"
                class="input-hover w-full cursor-pointer px-2 sm:px-3 py-2 border border-[var(--border-color)] text-[var(--text-color-light)] text-xs sm:text-sm font-semibold rounded-lg"
              >
                Medium
              </button>
              <button
                type="button"
                @click="setDifficulty(3)"
                :class="difficulty === 3 ? 'active-hard' : 'inactive'"
                class="input-hover w-full cursor-pointer px-2 sm:px-3 py-2 border border-[var(--border-color)] text-[var(--text-color-light)] text-xs sm:text-sm font-semibold rounded-lg"
              >
                Hard
              </button>
            </div>
          </div>

          <div class="flex items-start justify-center flex-col gap-1.5 w-full">
            <label class="text-sm font-semibold ml-0.5" :for="`${fieldId}-duration`"
              >Dauer (min) *</label
            >
            <input
              required
              v-model="duration"
              class="input-hover w-full px-3 py-1 border border-[var(--border-color)] rounded-lg outline-[var(--primary-color)] text-sm sm:text-base"
              type="number"
              :id="`${fieldId}-duration`"
              placeholder="30"
            />
          </div>
        </div>

        <div class="flex flex-col sm:flex-row items-start justify-center gap-3 w-full">
          <div class="flex items-start justify-center flex-col gap-1.5 w-full">
            <label class="text-sm font-semibold ml-0.5" :for="`${fieldId}-category`"
              >Kategorie</label
            >
            <select
              v-model="categoryId"
              class="input-hover w-full px-3 py-1 border border-[var(--border-color)] rounded-lg outline-[var(--primary-color)] text-sm sm:text-base"
              :id="`${fieldId}-category`"
            >
              <option :value="null">Auswählen</option>
              <option v-for="category in categoryData" :key="category.id" :value="category.id">
                {{ category.name }}
              </option>
            </select>
          </div>

          <div class="flex items-start justify-center flex-col gap-1.5 w-full">
            <label class="text-sm font-semibold ml-0.5" :for="`${fieldId}-due-date`"
              >Abschlussdatum</label
            >
            <input
              v-model="dueDate"
              class="input-hover cursor-pointer w-full px-3 py-1 border border-[var(--border-color)] rounded-lg outline-[var(--primary-color)] text-sm sm:text-base"
              type="date"
              :id="`${fieldId}-due-date`"
              placeholder="30"
            />
          </div>
        </div>

        <!-- divider-->
        <div class="h-0.5 bg-[var(--hover-light-color)] w-full"></div>

        <!-- submit & cancel-->
        <div
          class="w-full flex flex-col-reverse sm:flex-row justify-end items-stretch sm:items-center gap-2 sm:gap-3"
        >
          <button
            type="button"
            @click="cancel"
            class="w-full sm:w-auto hover:border-[var(--primary-color)] hover:text-[var(--primary-color)] transition duration-200 cursor-pointer px-4 py-2 bg-transparent border border-[var(--border-color)] rounded-lg text-[var(--text-color-light)] font-semibold text-sm sm:text-base"
          >
            Cancel
          </button>
          <button
            type="submit"
            :disabled="submitting"
            class="w-full sm:w-auto scale-animation-sm cursor-pointer px-4 py-2 bg-linear-to-r from-[var(--primary-color)] to-[var(--secondary-color)] border rounded-lg text-[var(--text-color-white)] font-semibold text-sm sm:text-base"
          >
            Task erstellen
          </button>
        </div>
      </form>

      <span v-if="error" class="text-[var(--error-color)] text-sm mt-2 block">{{ error }}</span>
    </div>
  </PopUpWindow>
</template>

<style scoped>
input,
textarea,
select {
  background-color: var(--surface-color);
  color: var(--text-color);
  padding: 9px 10px;
}

@media (min-width: 640px) {
  input,
  textarea,
  select {
    padding: 10px 10px;
  }
}

.active-easy {
  background-color: color-mix(in srgb, var(--accent-color) 12%, var(--surface-color));
  border-color: var(--accent-color);
  border-width: 1px;
  color: var(--accent-color);
}
.active-medium {
  background-color: color-mix(in srgb, var(--warning-color) 12%, var(--surface-color));
  border-color: var(--warning-color);
  border-width: 1px;
  color: var(--warning-color);
}
.active-hard {
  background-color: color-mix(in srgb, var(--error-color) 12%, var(--surface-color));
  border-color: var(--error-color);
  border-width: 1px;
  color: var(--error-color);
}
</style>
