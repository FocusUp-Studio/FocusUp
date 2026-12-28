<script lang="ts" setup>
import Tag from '@/components/ui/Tag.vue'
import { formatTime } from '@/utils/date.ts'
import { computed, ref, useId } from 'vue'

const props = defineProps<{
  taskTitle: string
  taskDescription: string
  timeMin: number
  xp: number
  date?: Date
  completed: boolean
  difficulty: number
  isChecked: boolean
  isCompleted: boolean
}>()

const emit = defineEmits<{
  (e: 'delete'): void
  (e: 'update'): void
  (e: 'checked'): void
}>()

function deleteTask() {
  emit('delete')
}

function updateTask() {
  emit('update')
}

const month = computed(() => {
  if (props.date == null) {
    return
  }
  return Intl.DateTimeFormat('de-CH', { month: 'short' }).format(props.date)
})
// task finished logic
const checkboxId = useId()
const isChecked = ref<boolean>(props.completed || props.isChecked)

function changeChecked() {
  isChecked.value = !isChecked.value
  emit('checked')
}
</script>

<template>
  <div
    :class="isChecked ? 'checked' : 'unchecked'"
    class="flex flex-col sm:flex-row min-h-[120px] shrink-0 group hover:!border-[var(--primary-color)] transition-all duration-100 overflow-hidden relative border-1 border-transparent cursor-pointer base-element w-full items-center justify-start gap-4"
  >
    <div
      class="h-full w-0.5 group-hover:bg-[var(--primary-color)] transition-all duration-100 bg-transparent absolute top-0 left-0"
    ></div>

    <div class="sm:hidden flex items-center justify-start gap-3 w-full">
      <label :for="`${checkboxId}-mobile`" class="inline container -translate-y-2.5">
        <span class="sr-only">{{ props.taskTitle }} auswählen</span>
        <input
          @click="changeChecked"
          type="checkbox"
          :id="`${checkboxId}-mobile`"
          :checked="isChecked"
          :disabled="props.isCompleted"
        />
        <span
          class="checkmark rounded-2xl"
          :style="{ backgroundColor: props.isCompleted ? 'var(--text-color-light)' : '' }"
        ></span>
      </label>

      <div class="flex flex-col items-start justify-center">
        <span class="title font-semibold truncate">{{ props.taskTitle }}</span>
        <span class="text-[var(--text-color-light)] text-sm line-clamp-2 sm:line-clamp-1">{{
          props.taskDescription
        }}</span>
      </div>
    </div>

    <label :for="`${checkboxId}-desktop`" class="hidden sm:inline container -translate-y-2.5">
      <span class="sr-only">{{ props.taskTitle }} auswählen</span>
      <input
        @click="changeChecked"
        type="checkbox"
        :id="`${checkboxId}-desktop`"
        :checked="isChecked"
        :disabled="props.isCompleted"
      />
      <span
        class="checkmark rounded-2xl"
        :style="{ backgroundColor: props.isCompleted ? 'var(--text-color-light)' : '' }"
      ></span>
    </label>

    <div class="flex items-center justify-between w-full">
      <div class="flex flex-col items-start justify-center">
        <span class="hidden sm:block title font-semibold truncate">{{ props.taskTitle }}</span>
        <span
          class="hidden sm:block text-[var(--text-color-light)] text-sm line-clamp-2 sm:line-clamp-1"
          >{{ props.taskDescription }}</span
        >
        <div class="mt-1 flex items-center justify-start gap-2">
          <!-- Tags-->
          <slot></slot>
          <Tag
            v-if="difficulty === 1 && !props.isCompleted && !props.isChecked"
            name="Einfach"
            color-hex="color-mix(in srgb, var(--accent-color) 12%, var(--surface-color))"
            text-color-hex="var(--accent-color)"
            border-color-hex="var(--accent-color)"
          ></Tag>
          <Tag
            v-if="difficulty === 2 && !props.isCompleted && !props.isChecked"
            name="Mittel"
            color-hex="color-mix(in srgb, var(--warning-color) 12%, var(--surface-color))"
            text-color-hex="var(--warning-color)"
            border-color-hex="var(--warning-color)"
          ></Tag>
          <Tag
            v-if="difficulty === 3 && !props.isCompleted && !props.isChecked"
            name="Schwer"
            color-hex="color-mix(in srgb, var(--error-color) 12%, var(--surface-color))"
            text-color-hex="var(--error-color)"
            border-color-hex="var(--error-color)"
          ></Tag>

          <Tag
            v-if="difficulty === 1 && (props.isCompleted || props.isChecked)"
            name="Einfach"
            color-hex="var(--border-color)"
            text-color-hex="var(--text-color-light)"
          ></Tag>
          <Tag
            v-if="difficulty === 2 && (props.isCompleted || props.isChecked)"
            name="Mittel"
            color-hex="var(--border-color)"
            text-color-hex="var(--text-color-light)"
          ></Tag>
          <Tag
            v-if="difficulty === 3 && (props.isCompleted || props.isChecked)"
            name="Schwer"
            color-hex="var(--border-color)"
            text-color-hex="var(--text-color-light)"
          ></Tag>

          <!-- Time-->
          <div
            class="text-nowrap flex gap-1 items-center justify-center rounded-lg px-2 py-1 text-xs font-semibold text-[var(--text-color-light)]"
          >
            <i class="fa-regular fa-clock"></i>
            <span>{{ props.timeMin }} Min.</span>
          </div>

          <!-- Date-->
          <div
            v-if="props.date !== null && props.date !== undefined"
            class="text-nowrap flex gap-1 items-center justify-center rounded-lg px-2 py-1 text-xs font-semibold text-[var(--text-color-light)]"
          >
            <i class="fa-regular fa-calendar"></i>
            <span>{{ `${formatTime(props.date.getDate())}. ${month}.` }}</span>
          </div>

          <!-- XP-->
          <div
            class="text-nowrap flex gap-1 items-center justify-center rounded-lg px-2 py-1 text-xs font-semibold text-[var(--text-color-light)]"
          >
            <span class="text-[var(--primary-color)]">+ {{ props.xp }} XP</span>
          </div>
        </div>
      </div>
      <div
        v-if="!props.isCompleted"
        class="group group-hover:opacity-100 group-focus-within:opacity-100 opacity-0 flex duration-200 transition items-center justify-center gap-2"
      >
        <button
          type="button"
          :aria-label="props.taskTitle + ' bearbeiten'"
          @click="updateTask"
          class="hover:bg-[var(--hover-light-color)] transition duration-200 cursor-pointer flex items-center justify-center text-[var(--text-color)] border-[var(--border-color)] border w-[35px] h-[35px] rounded-lg"
        >
          <i class="fa-solid fa-pencil"></i>
        </button>
        <button
          type="button"
          :aria-label="props.taskTitle + ' löschen'"
          @click="deleteTask"
          class="hover:border-[var(--error-color)] hover:text-[var(--error-color)] transition duration-200 border-1 border-transparent cursor-pointer flex items-center justify-center text-[var(--error-color)] bg-[color-mix(in_srgb,var(--error-color)_12%,var(--surface-color))] w-[35px] h-[35px] rounded-lg"
        >
          <i class="fa-solid fa-trash-can"></i>
        </button>
      </div>
    </div>
  </div>
</template>

<style scoped>
.checked {
  background-color: var(--hover-light-color);
}

.checked .title {
  text-decoration: line-through;
  color: var(--text-color-light);
}

.unchecked {
  text-decoration: none;
}

/* Customize the label (the container) */
.container {
  position: relative;
  padding-left: 35px;
  margin: 0;
  width: 20px;
  cursor: pointer;
  font-size: 22px;
  -webkit-user-select: none;
  -moz-user-select: none;
  -ms-user-select: none;
  user-select: none;
}

/* Hide the browser's default checkbox */
.container input {
  position: absolute;
  opacity: 0;
  cursor: pointer;
  height: 0;
  width: 0;
}

.container input:focus-visible ~ .checkmark {
  outline: 2px solid var(--text-color);
  outline-offset: 3px;
}

/* Create a custom checkbox */
.checkmark {
  position: absolute;
  top: 0;
  left: 0;
  height: 25px;
  width: 25px;
  background-color: transparent;
  border: 2px solid var(--text-color-light);
}

/* When the checkbox is checked, add a blue background */
.container input:checked ~ .checkmark {
  background-color: var(--accent-color);
  border: none;
}

/* Create the checkmark/indicator (hidden when not checked) */
.checkmark:after {
  content: '';
  position: absolute;
  display: none;
}

/* Show the checkmark when checked */
.container input:checked ~ .checkmark:after {
  display: block;
}

/* Style the checkmark/indicator */
.container .checkmark:after {
  left: 9px;
  top: 5px;
  width: 5px;
  height: 10px;
  border: solid var(--text-color-white);
  border-width: 0 3px 3px 0;
  -webkit-transform: rotate(45deg);
  -ms-transform: rotate(45deg);
  transform: rotate(45deg);
}
</style>
