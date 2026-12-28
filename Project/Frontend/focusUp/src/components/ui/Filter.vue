<script lang="ts" setup>
import PopUpWindow from '@/components/ui/PopUpWindow.vue'
import DefaultButton from '@/components/ui/DefaultButton.vue'
import { reactive, ref, useId, watch } from 'vue'
import type { Task } from '@/types/task.ts'
import type { Category } from '@/types/category.ts'
import { status } from '@/utils/status.ts'
import { difficulty } from '@/utils/difficulty.ts'

defineOptions({ name: 'TaskFilter' })

const props = defineProps<{
  isShown: boolean
  tasks: Task[]
  categories: Category[]
}>()

const emit = defineEmits<{
  (e: 'cancel'): void
  (e: 'submit', task: Task[]): void
}>()

function onCancel() {
  emit('cancel')
}

const isExtended = ref<boolean>(false)

const isActive = ref<string>('')

const selectedStatus = ref<string | null>(null)
const selectedDifficulty = ref<string | null>(null)
const selectedCategory = ref<string | null>(null)
const selectedLength = ref<string | null>(null)
const selectedDueDate = ref<string | null>(null)
const dateFieldId = useId()
const selectedFromDate = ref<string | null>(null)
const selectedToDate = ref<string | null>(null)

const filter = reactive({
  status: selectedStatus,
  difficulty: selectedDifficulty,
  category: selectedCategory,
  length: selectedLength,
  dueDate: selectedDueDate,
  fromDate: selectedFromDate,
  toDate: selectedToDate,
})

watch(
  filter,
  () => {
    isActive.value = ''
  },
  { flush: 'sync' },
)

function dueToday(task: Task, now: Date) {
  return task.dueDate?.toDateString() === now.toDateString() && !task.completedAt
}

function matchesQuickFilter(task: Task, active: string, now: Date) {
  switch (active) {
    case 'today':
      return dueToday(task, now)
    case 'highXp':
      return task.xp >= 100
    case 'lowXp':
      return task.xp <= 30
    case 'shortTasks':
      return task.durationMin <= 15
    default:
      return true
  }
}

function matchesDuration(task: Task, length: string | null) {
  switch (length) {
    case '<30':
      return task.durationMin < 30
    case '30-60':
      return task.durationMin >= 30 && task.durationMin <= 60
    case '>60':
      return task.durationMin > 60
    default:
      return true
  }
}

function matchesDueDate(task: Task, selection: string | null, now: Date) {
  switch (selection) {
    case 'overdue':
      return !!task.dueDate && task.dueDate <= now && task.completedAt === undefined
    case 'today':
      return dueToday(task, now)
    case 'week': {
      const weekStart = new Date(now)
      weekStart.setHours(0, 0, 0, 0)
      weekStart.setDate(weekStart.getDate() - ((weekStart.getDay() + 6) % 7))
      const nextWeekStart = new Date(weekStart)
      nextWeekStart.setDate(nextWeekStart.getDate() + 7)
      return (
        !!task.dueDate &&
        task.dueDate >= weekStart &&
        task.dueDate < nextWeekStart &&
        !task.completedAt
      )
    }
    default:
      return true
  }
}

function matchesRange(task: Task) {
  if (selectedFromDate.value === null || selectedToDate.value === null) return true
  const fromDate = new Date(`${selectedFromDate.value}T00:00:00`)
  const endDate = new Date(`${selectedToDate.value}T00:00:00`)
  endDate.setDate(endDate.getDate() + 1)
  return !!task.dueDate && task.dueDate >= fromDate && task.dueDate < endDate
}

function matchesExtendedFilters(task: Task, now: Date) {
  if (selectedStatus.value !== null && status[task.status] !== selectedStatus.value) return false
  if (
    selectedDifficulty.value !== null &&
    difficulty[task.difficulty]?.toLowerCase() !== selectedDifficulty.value
  )
    return false
  if (selectedCategory.value !== null && task.categoryId !== Number(selectedCategory.value))
    return false
  return (
    matchesDuration(task, selectedLength.value) &&
    matchesDueDate(task, selectedDueDate.value, now) &&
    matchesRange(task)
  )
}

function onSubmit(): void {
  const now = new Date()
  const active = isActive.value
  const filteredTasks = active
    ? props.tasks.filter((task) => matchesQuickFilter(task, active, now))
    : props.tasks.filter((task) => matchesExtendedFilters(task, now))
  emit('submit', filteredTasks)
}

function selectQuickFilter(value: string) {
  resetFilters()
  isActive.value = value
}

function resetFilters() {
  selectedStatus.value = null
  selectedDifficulty.value = null
  selectedCategory.value = null
  selectedLength.value = null
  selectedDueDate.value = null
  selectedFromDate.value = null
  selectedToDate.value = null
}
</script>

<template>
  <PopUpWindow :style="props.isShown ? '' : 'display: none'" @cancel="onCancel" title="Filter">
    <div class="h-[1px] w-full bg-[var(--border-color)] my-3"></div>
    <div>
      <span class="subtitle">Schnellfilter</span>
      <div class="grid grid-cols-1 sm:grid-cols-2 gap-2 mt-2">
        <div
          @click="selectQuickFilter('today')"
          :class="isActive === 'today' ? 'active-quick-filter' : ''"
          class="hover:bg-[var(--hover-light-color)] duration-75 transition flex items-center justify-center gap-2 border border-[var(--border-color)] rounded-full px-4 py-2 text-sm cursor-pointer"
        >
          <div class="flex items-center justify-center">
            <i class="fa-regular fa-calendar"></i>
          </div>
          <button class="cursor-pointer">Heute</button>
        </div>

        <div
          @click="selectQuickFilter('lowXp')"
          :class="isActive === 'lowXp' ? 'active-quick-filter' : ''"
          class="hover:bg-[var(--hover-light-color)] duration-75 transition flex items-center justify-center gap-2 border border-[var(--border-color)] rounded-full px-4 py-2 text-sm cursor-pointer"
        >
          <div class="flex items-center justify-center">
            <i class="fa-solid fa-battery-quarter"></i>
          </div>
          <button class="cursor-pointer">Wenig XP</button>
        </div>

        <div
          @click="selectQuickFilter('highXp')"
          :class="isActive === 'highXp' ? 'active-quick-filter' : ''"
          class="hover:bg-[var(--hover-light-color)] duration-75 transition flex items-center justify-center gap-2 border border-[var(--border-color)] rounded-full px-4 py-2 text-sm cursor-pointer"
        >
          <div class="flex items-center justify-center">
            <i class="fa-regular fa-star"></i>
          </div>
          <button class="cursor-pointer">Hohes XP</button>
        </div>

        <div
          @click="selectQuickFilter('shortTasks')"
          :class="isActive === 'shortTasks' ? 'active-quick-filter' : ''"
          class="hover:bg-[var(--hover-light-color)] duration-75 transition flex items-center justify-center gap-2 border border-[var(--border-color)] rounded-full px-4 py-2 text-sm cursor-pointer"
        >
          <div class="flex items-center justify-center">
            <i class="fa-solid fa-exclamation"></i>
          </div>
          <button class="cursor-pointer">Kurze Aufgaben</button>
        </div>
      </div>
    </div>

    <div class="h-[1px] w-full bg-[var(--border-color)] my-4"></div>

    <div class="mt-3">
      <button
        @click="isExtended = !isExtended"
        class="flex items-center justify-between gap-2 w-full cursor-pointer hover:bg-[var(--hover-light-color)] duration-75 transition rounded-lg py-2"
      >
        <span class="subtitle">Erweiterter Filter</span>
        <i v-if="!isExtended" class="fa-solid fa-angle-down"></i>
        <i v-if="isExtended" class="fa-solid fa-angle-up"></i>
      </button>

      <div :style="isExtended ? '' : 'display: none'">
        <div class="mt-3 grid grid-cols-1 lg:grid-cols-2 gap-5">
          <div>
            <span class="subtitle">Status</span>
            <div class="flex flex-wrap items-center justify-start gap-2 mt-2">
              <DefaultButton
                v-model="selectedStatus"
                name="status"
                text="Offen"
                value="Open"
              ></DefaultButton>
              <DefaultButton
                v-model="selectedStatus"
                name="status"
                text="In Bearbeitung"
                value="InProgress"
              ></DefaultButton>
              <DefaultButton
                v-model="selectedStatus"
                name="status"
                text="Erledigt"
                value="Completed"
              ></DefaultButton>
            </div>
          </div>

          <div>
            <span class="subtitle">Schwierigkeit</span>
            <div class="flex flex-wrap items-center justify-start gap-2 mt-2">
              <DefaultButton
                v-model="selectedDifficulty"
                value="easy"
                name="diff"
                text="Einfach"
              ></DefaultButton>
              <DefaultButton
                v-model="selectedDifficulty"
                value="middle"
                name="diff"
                text="Mittel"
              ></DefaultButton>
              <DefaultButton
                v-model="selectedDifficulty"
                value="hard"
                name="diff"
                text="Schwer"
              ></DefaultButton>
            </div>
          </div>
        </div>

        <div class="mt-3">
          <span class="subtitle">Kategorie</span>
          <div class="flex flex-wrap items-center justify-start gap-2 mt-2">
            <DefaultButton
              v-for="category in props.categories"
              :key="category.id"
              v-model="selectedCategory"
              :value="String(category.id)"
              name="category"
              :text="category.name"
            ></DefaultButton>
          </div>
        </div>

        <div class="mt-3 grid grid-cols-1 lg:grid-cols-2 gap-5">
          <div>
            <span class="subtitle">Dauer</span>
            <div class="flex flex-wrap items-center justify-start gap-2 mt-2">
              <DefaultButton
                v-model="selectedLength"
                value="<30"
                name="time"
                text="<30 Min"
              ></DefaultButton>
              <DefaultButton
                v-model="selectedLength"
                value="30-60"
                name="time"
                text="30 - 60 Min"
              ></DefaultButton>
              <DefaultButton
                v-model="selectedLength"
                value=">60"
                name="time"
                text=">60 Min"
              ></DefaultButton>
            </div>
          </div>

          <div>
            <span class="subtitle">Fälligkeit</span>
            <div class="flex flex-wrap items-center justify-start gap-2 mt-2">
              <DefaultButton
                v-model="selectedDueDate"
                value="overdue"
                name="dueTo"
                text="Überfällig"
              ></DefaultButton>
              <DefaultButton
                v-model="selectedDueDate"
                value="today"
                name="dueTo"
                text="Heute"
              ></DefaultButton>
              <DefaultButton
                v-model="selectedDueDate"
                value="week"
                name="dueTo"
                text="Diese Woche"
              ></DefaultButton>
            </div>
          </div>
        </div>

        <div class="mt-3">
          <span class="subtitle">Zeitraum</span>
          <div class="grid grid-cols-1 sm:grid-cols-[1fr_auto_1fr] items-center gap-2 mt-2">
            <div
              class="w-full cursor-pointer flex items-center justify-center gap-2 px-4 py-2 text-sm rounded-lg border border-[var(--border-color)]"
            >
              <label class="sr-only" :for="`${dateFieldId}-from`">Zeitraum von</label>
              <input
                :id="`${dateFieldId}-from`"
                v-model="selectedFromDate"
                class="outline-none cursor-pointer w-full bg-transparent"
                type="date"
              />
            </div>

            <div
              class="hidden sm:flex h-full items-center justify-center text-sm text-[var(--text-color-light)]"
            >
              <i class="fa-solid fa-arrow-right"></i>
            </div>

            <div
              class="w-full cursor-pointer flex items-center justify-center gap-2 px-4 py-2 text-sm rounded-lg border border-[var(--border-color)]"
            >
              <label class="sr-only" :for="`${dateFieldId}-to`">Zeitraum bis</label>
              <input
                :id="`${dateFieldId}-to`"
                v-model="selectedToDate"
                class="outline-none cursor-pointer w-full bg-transparent"
                type="date"
              />
            </div>
          </div>
        </div>
      </div>

      <div class="w-full h-[1px] bg-[var(--border-color)] rounded-full my-5"></div>

      <div class="flex flex-col sm:flex-row sm:items-center sm:justify-end gap-3">
        <div
          class="grid grid-cols-1 sm:grid-cols-2 items-center justify-center gap-2 w-full sm:w-auto"
        >
          <button
            @click="resetFilters"
            class="hover:bg-[color-mix(in_srgb,var(--error-color)_12%,var(--surface-color))] hover:border-[var(--error-color)] hover:text-[var(--error-color)] transition duration-75 cursor-pointer px-3 py-2 text-[var(--text-color-light)] border border-[var(--border-color)] rounded-lg text-xs"
          >
            Alles zurücksetzen
          </button>

          <button
            @click="onSubmit"
            class="hover:bg-[var(--primary-color-light)] hover:border-[var(--primary-color)] hover:text-[var(--primary-color)] transition duration-75 cursor-pointer px-3 py-2 text-[var(--text-color-light)] border border-[var(--border-color)] rounded-lg text-xs"
          >
            Anwenden
          </button>
        </div>
      </div>
    </div>
  </PopUpWindow>
</template>

<style scoped>
.subtitle {
  text-transform: uppercase;
  color: var(--text-color-light);
  font-size: var(--text-sm);
  line-height: calc(1.25 / 0.875);
}

.active-quick-filter {
  background: var(--primary-color-light);
  border-color: var(--primary-color);
  color: var(--primary-color);
}
</style>
