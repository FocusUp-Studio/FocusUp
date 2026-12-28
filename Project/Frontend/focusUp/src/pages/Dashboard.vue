<script lang="ts" setup>
import { getUserError } from '@/utils/userError'
import NavAuth from '@/components/layout/NavAuth.vue'
import StatsOverviewCard from '@/components/ui/StatsOverviewCard.vue'
import StatsCompletedTask from '@/components/ui/StatsCompletedTask.vue'
import CurrentWeekStats from '@/components/ui/CurrentWeekStats.vue'

import VChart from 'vue-echarts'
import { computed, onMounted, onUnmounted, ref, watchEffect } from 'vue'
import { use } from 'echarts/core'
import { CanvasRenderer } from 'echarts/renderers'
import { LineChart } from 'echarts/charts'
import { GridComponent, TooltipComponent, LegendComponent } from 'echarts/components'
import GreetingsSection from '@/components/ui/GreetingsSection.vue'
import { useStatsStore } from '@/stores/statsStore.ts'
import type { Dashboard } from '@/types/dashboard.ts'
import type { Stats } from '@/types/stats.ts'
import type { Productivity } from '@/types/productivity.ts'
import { formatTime } from '@/utils/date.ts'
import type { User } from '@/types/user.ts'
import { useAuthStore } from '@/stores/authStore.ts'
import CreateTask from '@/components/ui/CreateTask.vue'
import type { CreateTaskType } from '@/types/createTaskType.ts'
import { useTaskStore } from '@/stores/taskStore.ts'
import PlaceholderLastComplTask from '@/components/ui/PlaceholderLastComplTask.vue'
import { applyUIMode } from '@/utils/modeUI.ts'
import Loading from '@/components/ui/Loading.vue'

defineOptions({ name: 'DashboardPage' })

// today
const date = computed(() => {
  return new Date()
})
const today = date.value.getDay() === 0 ? 7 : date.value.getDay()

const weekLength = computed(() => {
  return date.value.getDay() === 0 ? 7 : date.value.getDay()
})

// username
const authStore = useAuthStore()
const authInfo = ref<User | null>(null)

// dashboard get data
const statsStore = useStatsStore()
const error = ref<string | null>(null)

const dashboardInfo = ref<Dashboard | null>(null)
const statsInfoWeek = ref<Stats | null>(null)
const prodInfoWeek = ref<Productivity[] | null>(null)
const prodInfoInd = ref<Productivity[] | null>(null)

use([CanvasRenderer, LineChart, GridComponent, TooltipComponent, LegendComponent])

const chartDayLength = ref<number>(14)
const chartError = ref(false)

watchEffect(async (onCleanup) => {
  const days = chartDayLength.value
  let active = true
  onCleanup(() => {
    active = false
  })
  chartError.value = false
  try {
    const data = await getProductivity(days)
    if (!active) return
    prodInfoInd.value = data
    chartError.value = data === null
  } catch {
    // Keep other dashboard cards usable and never surface raw server errors.
    if (!active) return
    prodInfoInd.value = null
    chartError.value = true
  }
})

const labels = computed(() => {
  return prodInfoInd.value?.map(
    (t) =>
      `${formatTime(t.date.getDate())}. ${t.date.toLocaleDateString('de-CH', {
        month: 'short',
      })}`,
  )
})
const values = computed(() => {
  return prodInfoInd.value?.map((t) => t.xpGained)
})

function getCssVariables(name: string): string {
  return getComputedStyle(document.documentElement).getPropertyValue(name).trim()
}

const borderColor = getCssVariables('--border-color')

const option = computed(() => ({
  tooltip: {
    trigger: 'axis',
  },
  grid: {
    left: 20,
    right: 20,
    bottom: 20,
    top: 30,
    containLabel: true,
  },
  xAxis: {
    type: 'category',
    data: labels.value,
  },
  yAxis: {
    type: 'value',
    splitLine: {
      lineStyle: {
        color: borderColor,
      },
    },
  },
  series: [
    {
      name: 'XP',
      type: 'line',
      data: values.value,
      smooth: true,
      lineStyle: {
        color: 'rgb(20, 184, 166)',
      },
      itemStyle: {
        color: 'rgb(20, 184, 166)',
      },
    },
  ],
}))

// chart logic
const active = ref<number>(0)
function selectChartRange(index: number, days: number) {
  setActive(index)
  chartDayLength.value = days
}

function setActive(value: number) {
  active.value = value
}

function isActive(i: number) {
  return active.value === i
}

// dashboard data
const totalXp = computed(() => dashboardInfo.value?.totalXp ?? 0)

const currLvl = computed(() => dashboardInfo.value?.level ?? 0)
const xpCurr = computed(() => dashboardInfo.value?.xpCurrent ?? 0)
const xpNext = computed(() => dashboardInfo.value?.xpNext ?? 0)
const progressToNextLevel = computed(() =>
  Math.floor((dashboardInfo.value?.progressToNextLevel ?? 0) * 100),
)

const streakCount = computed(() => dashboardInfo.value?.streakCount ?? 0)
const tasksDone = computed(() => dashboardInfo.value?.tasksDone ?? 0)
const tasksOpen = computed(() => dashboardInfo.value?.tasksOpen ?? 0)

const lastCompletedTasks = computed(() => dashboardInfo.value?.lastCompletedTasks ?? [])

// stats data
const xpWeek = computed(() => statsInfoWeek.value?.totalXp ?? 0)

const todayStatsDay = ref<Stats | null>(null)
const taskDoneToday = computed(() => todayStatsDay.value?.tasksDone)

// productivity data
const tasksDoneWeek = computed(
  () => prodInfoWeek.value?.reduce((n, { completedTasks }) => n + completedTasks, 0) ?? 0,
)
const focusTimeWeek = computed(
  () =>
    Math.round(
      ((prodInfoWeek.value?.reduce((n, { timeSpent }) => n + timeSpent, 0) ?? 0) / 60) * 10,
    ) / 10,
)

const loadingDashboard = ref(true)
let isMounted = true
onMounted(async () => {
  applyUIMode()

  try {
    await statsStore.dashboard('20')
    dashboardInfo.value = statsStore.dashboardData

    await statsStore.stats(weekLength.value)
    statsInfoWeek.value = statsStore.statsData

    await statsStore.stats(1)
    todayStatsDay.value = statsStore.statsData

    await statsStore.productivity(weekLength.value)
    prodInfoWeek.value = statsStore.productivityData

    await taskStore.getAllTasks()

    await authStore.me()
    authInfo.value = authStore.user

    if (!isMounted) {
      return
    }
  } catch (e) {
    error.value = getUserError(e)
  } finally {
    loadingDashboard.value = false
  }
})

onUnmounted(() => {
  isMounted = false
})

async function getProductivity(lengthDay: number) {
  return await statsStore.productivity(lengthDay)
}

// show pop-up task
const taskStore = useTaskStore()
const showPopUpTask = ref<boolean>(false)

async function submitTask(task: CreateTaskType): Promise<boolean> {
  taskStore.error = null
  try {
    const taskId = await taskStore.createTask(task)
    if (taskId === undefined) return false

    showPopUpTask.value = false
    return true
  } catch (e) {
    taskStore.error = getUserError(e)
    return false
  }
}

// success for all task in percent
const successRate = computed(() => {
  const tasks = taskStore.allTasksData ?? []

  const completedTasksWithDueDate = tasks.filter((task) => {
    return task.completedAt && task.dueDate
  })

  if (completedTasksWithDueDate.length === 0) return 100

  const completedInTime = completedTasksWithDueDate.filter((task) => {
    return new Date(task.completedAt!) <= new Date(task.dueDate!)
  })

  return Math.round((completedInTime.length / completedTasksWithDueDate.length) * 100)
})
</script>

<template>
  <CreateTask :is-shown="showPopUpTask" @cancel="showPopUpTask = false" @submit="submitTask" />

  <NavAuth />

  <Loading v-if="loadingDashboard"></Loading>

  <main v-else class="w-full max-w-[80rem] mx-auto px-4 sm:px-6 lg:px-8">
    <!-- Greeting Section-->
    <GreetingsSection
      title="Willkommen zurück,"
      :user-name="authInfo?.username"
      subtitle="Du bist auf einem guten Weg, bleib dran!"
    />

    <!-- Card overview section-->
    <section>
      <div class="grid grid-cols-2 lg:grid-cols-4 gap-4 auto-rows-min">
        <StatsOverviewCard svg="fa-solid fa-star" stats-name="Gesamt XP" :statsValue="totalXp">
          <span>
            <em class="text-[var(--accent-color)]">+{{ xpWeek }} XP</em> diese Woche
          </span>
        </StatsOverviewCard>

        <StatsOverviewCard svg="fa-solid fa-chart-line" stats-name="Level" :stats-value="currLvl">
          <div>
            <div
              class="w-full bg-[var(--background-color)] h-2 rounded-full overflow-hidden mb-2.5"
            >
              <div
                :style="{ width: `${progressToNextLevel}%` }"
                class="h-full bg-linear-to-r from-[var(--primary-color)] to-[var(--secondary-color)] rounded-full"
              ></div>
            </div>
            <span class="hidden md:block">{{ xpCurr }} / {{ xpNext }} XP zum nächsten Level</span>
            <span class="block md:hidden">{{ xpCurr }} / {{ xpNext }} XP</span>
          </div>
        </StatsOverviewCard>

        <StatsOverviewCard svg="fa-solid fa-fire" stats-name="Streak" :stats-value="streakCount">
          <span>Tage in Folge</span>
          <div class="grid grid-cols-7 gap-2 mt-2">
            <div
              v-for="i in 7"
              :key="i"
              class="h-1.5 bg-[var(--background-color)] rounded-full"
              :class="i <= today && i > today - (streakCount ?? 0) ? 'streak-on' : 'streak-off'"
            ></div>
          </div>
        </StatsOverviewCard>

        <StatsOverviewCard
          svg="fa-solid fa-check"
          stats-name="Erledigte Tasks"
          :stats-value="tasksDone"
        >
          <span>
            <em class="text-[var(--accent-color)]">+{{ taskDoneToday }}</em> heute -
            {{ tasksOpen }} offen
          </span>
        </StatsOverviewCard>
      </div>
    </section>

    <!-- Last completed tasks & quick actions-->
    <section class="grid grid-cols-1 lg:grid-cols-6 gap-4">
      <!-- Title -->
      <div
        class="box-hover-animation order-2 lg:order-1 lg:col-span-4 bg-[var(--surface-color)] gen-padding rounded-2xl shadow-lg"
      >
        <div class="flex justify-between gap-3">
          <h2 class="font-semibold">Letzte erledigte Tasks</h2>
          <RouterLink
            to="/allCompletedTasks"
            class="hidden sm:flex color-change-secondary-animation cursor-pointer items-center justify-start sm:justify-center gap-1 text-[var(--primary-color)] text-sm font-semibold"
          >
            <span>Alle ansehen</span>
            <div>
              <i class="fa-solid fa-arrow-right"></i>
            </div>
          </RouterLink>

          <RouterLink
            to="/allCompletedTasks"
            class="flex sm:hidden color-change-secondary-animation cursor-pointer items-center justify-start sm:justify-center gap-1 text-[var(--primary-color)] text-sm font-semibold"
          >
            <div
              class="flex items-center justify-center border-2 border-[var(--primary-color)] w-[30px] h-[30px] rounded-full"
            >
              <i class="fa-solid fa-arrow-right"></i>
            </div>
          </RouterLink>
        </div>

        <!-- Tasks -->
        <div class="grid grid-cols-1 grid-rows-5 gap-3 mt-4">
          <template v-if="!taskStore.loading">
            <StatsCompletedTask
              v-for="task in lastCompletedTasks.slice(0, 5)"
              :key="task.id"
              :title="task.title"
              :date="task.createdAt"
              :xp="task.xpAwarded"
            />
          </template>

          <template v-if="taskStore.loading || lastCompletedTasks.length === 0">
            <PlaceholderLastComplTask v-for="i in 5" :key="i" />
          </template>
        </div>
      </div>

      <div
        class="box-hover-animation lg:col-span-2 bg-[var(--surface-color)] rounded-2xl gen-padding shadow-lg"
      >
        <h2 class="font-bold">Schnelle Aktionen</h2>

        <!-- Quick Actions-->
        <div class="mb-4">
          <div
            @click="showPopUpTask = true"
            class="select-none scale-animation-sm flex items-center justify-start mt-4 gap-2 bg-linear-to-r from-[var(--primary-color)] to-[var(--secondary-color)] text-[var(--text-color-white)] rounded-xl px-4 py-4 cursor-pointer"
          >
            <div
              class="w-[30px] h-[30px] flex items-center justify-center text-[var(--primary-color-white)] bg-white/20 backdrop-blur-2lg rounded-lg shrink-0"
            >
              <i class="fa-solid fa-plus text-sm"></i>
            </div>
            <span class="font-semibold">Task erstellen</span>
          </div>

          <RouterLink
            to="/tasks"
            class="group select-none hover:border-[var(--secondary-color)] hover:text-[var(--secondary-color)] transition duration-200 flex items-center justify-start mt-4 gap-2 bg-[var(--background-color)] border border-[var(--border-color)] rounded-xl px-4 py-4 cursor-pointer"
          >
            <div
              class="w-[30px] h-[30px] text-[var(--text-color)] group-hover:text-[var(--secondary-color)] flex items-center justify-center rounded-lg bg-[var(--surface-color)] shrink-0"
            >
              <i class="fa-solid fa-list-check text-sm"></i>
            </div>
            <span class="font-semibold">Tasks anzeigen</span>
          </RouterLink>
        </div>

        <!-- Stats Current Week-->
        <span class="uppercase text-[var(--text-color-light)] text-sm font-semibold">
          Diese Woche
        </span>

        <div class="grid grid-cols-2 lg:grid-cols-2 gap-3 mt-4">
          <CurrentWeekStats :stats-value="tasksDoneWeek" name="Tasks" />
          <CurrentWeekStats :stats-value="focusTimeWeek" name="Fokus" digit="h" />
          <CurrentWeekStats
            :stats-value="xpWeek"
            name="XP Gewonnen"
            digit="+"
            color-tailwind="text-[var(--primary-color)]"
          />
          <CurrentWeekStats
            :stats-value="successRate"
            name="Erfolgsquote"
            digit="%"
            color-tailwind="text-[var(--accent-color)]"
          />
        </div>
      </div>
    </section>

    <!-- Productivity over time -->
    <section
      class="hidden sm:block box-hover-animation bg-[var(--surface-color)] rounded-2xl gen-padding shadow-lg"
    >
      <div class="flex flex-row justify-between gap-4">
        <div>
          <h2 class="font-bold tracking-wide">Produktivität über Zeit</h2>
          <span class="font-semibold text-sm text-[var(--text-color-light)]">XP pro Tag</span>
        </div>

        <div
          class="flex flex-col sm:flex-row sm:items-center sm:justify-end gap-3 sm:gap-4 text-[var(--text-color-light)] font-semibold text-sm"
        >
          <div class="flex items-center justify-start gap-2">
            <div class="w-[10px] h-[10px] rounded-full bg-[var(--primary-color)] shrink-0"></div>
            <span>Tasks erledigt</span>
          </div>

          <div class="flex items-center justify-start sm:justify-end gap-1.5">
            <button
              class="hover:dark:bg-[var(--hover-light-color)] transition duration-200 cursor-pointer px-2.5 py-1 rounded-lg"
              @click="selectChartRange(0, 14)"
              :class="{ chartActive: isActive(0) }"
            >
              14T
            </button>
            <button
              class="hover:dark:bg-[var(--hover-light-color)] transition duration-200 cursor-pointer px-2.5 py-1 rounded-lg"
              @click="selectChartRange(1, 30)"
              :class="{ chartActive: isActive(1) }"
            >
              1M
            </button>
            <button
              class="hover:dark:bg-[var(--hover-light-color)] transition duration-200 cursor-pointer px-2.5 py-1 rounded-lg"
              @click="selectChartRange(2, 90)"
              :class="{ chartActive: isActive(2) }"
            >
              3M
            </button>
          </div>
        </div>
      </div>

      <p v-if="chartError" role="alert" class="mt-3 text-sm text-[var(--error-color)]">
        Die Produktivitätsdaten konnten nicht geladen werden.
      </p>
      <div class="w-full h-[220px] sm:h-[260px] mt-4">
        <VChart class="h-full w-full" :option="option" autoresize />
      </div>
    </section>
  </main>
</template>

<style scoped>
.chartActive {
  background-color: var(--primary-color-light);
  color: var(--primary-color);
}

.streak-on {
  background-color: var(--primary-color);
}

.streak-off {
  background-color: var(--background-color);
}
</style>
