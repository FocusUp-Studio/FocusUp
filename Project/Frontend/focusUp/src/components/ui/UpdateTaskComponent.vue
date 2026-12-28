<script lang="ts" setup>
import { getUserError } from '@/utils/userError'
import { onMounted, ref, watch, useId } from 'vue'
import { useCategoryStore } from '@/stores/categoryStore.ts'
import type { Category } from '@/types/category.ts'
import PopUpWindow from '@/components/ui/PopUpWindow.vue'
import type { Task } from '@/types/task.ts'
import type { UpdateTask } from '@/types/updateTask.ts'
import { status } from '@/utils/status.ts'
import { formatDate } from '@/utils/date.ts'

const props = defineProps<{
  task: Task
}>()

const emit = defineEmits<{
  (e: 'submit', taskId: number, task: UpdateTask): void
  (e: 'cancel'): void
}>()

const fieldId = useId()

const title = ref<string>(props.task.title)
const description = ref<string>(props.task.description)
const difficulty = ref<number | null>(props.task.difficulty)
const duration = ref<number | null>(props.task.durationMin)
const categoryId = ref<number | null>(props.task.categoryId ?? null)
const dueDate = ref<string | null>(props.task.dueDate ? formatDate(props.task.dueDate) : null)

watch(
  () => props.task,
  (task) => {
    title.value = task.title
    description.value = task.description
    difficulty.value = task.difficulty
    duration.value = task.durationMin
    categoryId.value = task.categoryId ?? null
    dueDate.value = props.task.dueDate ? formatDate(props.task.dueDate) : null
  },
  { immediate: true },
)

const error = ref<string | null>(null)
function submit() {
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

  const task: UpdateTask = {
    title: title.value,
    description: description.value,
    difficulty: diff,
    durationMin: duration.value,
    categoryId: categoryId.value ?? undefined,
    dueDate: dueDate.value ?? undefined,
    status: status[1] ?? 'Open',
  }

  emit('submit', props.task.id, task)
}

function cancel() {
  emit('cancel')
}

function setDifficulty(diff: number) {
  difficulty.value = diff
}

const categoryStore = useCategoryStore()
const categoryData = ref<Category[] | null>(null)

onMounted(async () => {
  try {
    await categoryStore.getAllCategories()
    categoryData.value = categoryStore.categoriesData
  } catch (e) {
    error.value = getUserError(e)
  }
})
</script>

<template>
  <PopUpWindow @cancel="cancel" title="Bearbeite deine Task">
    <!-- Inputs-->
    <form @submit.prevent="submit" class="w-full flex flex-col gap-5 mt-6">
      <div class="flex items-start justify-center flex-col gap-1.5">
        <label class="text-sm font-semibold ml-0.5" :for="`${fieldId}-title`">Task Titel *</label>
        <input
          required
          v-model="title"
          class="input-hover w-full px-3 py-1 border border-[var(--border-color)] rounded-lg outline-[var(--primary-color)]"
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
          class="input-hover w-full px-3 py-1 border border-[var(--border-color)] rounded-lg outline-[var(--primary-color)] h-[100px]"
          :id="`${fieldId}-description`"
          placeholder="Füge details oder notizen hinzu ..."
        ></textarea>
      </div>

      <div class="flex items-start justify-center gap-3 w-full">
        <div class="flex items-start justify-center flex-col gap-1.5 w-full h-full">
          <span class="text-sm font-semibold ml-0.5">Schwierigkeit *</span>
          <div class="flex items-start justify-center gap-1.5 w-full">
            <button
              type="button"
              @click="setDifficulty(1)"
              :class="difficulty === 1 ? 'active-easy' : 'inactive'"
              class="input-hover w-full cursor-pointer px-3 py-2 border border-[var(--border-color)] text-[var(--text-color-light)] text-sm font-semibold rounded-lg"
            >
              Einfach
            </button>
            <button
              type="button"
              @click="setDifficulty(2)"
              :class="difficulty === 2 ? 'active-medium' : 'inactive'"
              class="input-hover w-full cursor-pointer px-3 py-2 border border-[var(--border-color)] text-[var(--text-color-light)] text-sm font-semibold rounded-lg"
            >
              Mittel
            </button>
            <button
              type="button"
              @click="setDifficulty(3)"
              :class="difficulty === 3 ? 'active-hard' : 'inactive'"
              class="input-hover w-full cursor-pointer px-3 py-2 border border-[var(--border-color)] text-[var(--text-color-light)] text-sm font-semibold rounded-lg"
            >
              Schwer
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
            class="input-hover w-full px-3 py-1 border border-[var(--border-color)] rounded-lg outline-[var(--primary-color)]"
            type="number"
            :id="`${fieldId}-duration`"
            placeholder="30"
          />
        </div>
      </div>

      <div class="flex items-start justify-center gap-3 w-full">
        <div class="flex items-start justify-center flex-col gap-1.5 w-full">
          <label class="text-sm font-semibold ml-0.5" :for="`${fieldId}-category`">Kategorie</label>
          <select
            v-model="categoryId"
            class="input-hover w-full px-3 py-1 border border-[var(--border-color)] rounded-lg outline-[var(--primary-color)]"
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
            class="input-hover cursor-pointer w-full px-3 py-1 border border-[var(--border-color)] rounded-lg outline-[var(--primary-color)]"
            type="date"
            :id="`${fieldId}-due-date`"
          />
        </div>
      </div>

      <!-- divider-->
      <div class="h-0.5 bg-[var(--hover-light-color)] w-full"></div>

      <!-- submit & cancel-->
      <div class="w-full flex justify-end items-center gap-3">
        <button
          type="button"
          @click="cancel"
          class="hover:border-[var(--primary-color)] hover:text-[var(--primary-color)] transition duration-200 cursor-pointer px-4 py-2 bg-transparent border border-[var(--border-color)] rounded-lg text-[var(--text-color-light)] font-semibold"
        >
          Cancel
        </button>
        <button
          type="submit"
          class="scale-animation-sm cursor-pointer px-4 py-2 bg-linear-to-r from-[var(--primary-color)] to-[var(--secondary-color)] border rounded-lg text-[var(--text-color-white)] font-semibold"
        >
          Task bearbeiten
        </button>
      </div>
    </form>

    <span v-if="error" class="text-[var(--error-color)]">{{ error }}</span>
  </PopUpWindow>
</template>

<style scoped>
input,
textarea,
select {
  background-color: var(--surface-color);
  color: var(--text-color);
  padding: 10px 10px;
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
