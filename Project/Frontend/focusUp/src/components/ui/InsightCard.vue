<script lang="ts" setup>
const props = defineProps<{
  title: string
  cardValue: string
  description: string
  svg: string
  type: string
}>()
</script>

<template>
  <div :class="type" class="select-none base-element w-full">
    <div class="flex items-center justify-start gap-3">
      <!-- svg-->
      <div
        class="svgEl flex items-center justify-center rounded-lg w-[35px] h-[35px] bg-[var(--primary-color-light)] border border-[var(--primary-color)] text-[var(--primary-color)]"
      >
        <i :class="props.svg"></i>
      </div>

      <!-- title and value-->
      <div class="flex flex-col items-start justify-center">
        <span class="title uppercase text-[var(--text-color-light)] text-xs font-semibold">{{
          props.title
        }}</span>
        <span class="font-semibold text-lg">{{ props.cardValue }}</span>
      </div>
    </div>

    <!-- description-->
    <div class="mt-3">
      <p class="description text-sm text-[var(--text-color-light)]">{{ props.description }}</p>
    </div>

    <div>
      <slot></slot>
    </div>
  </div>
</template>

<style scoped>
.success {
  --insight-color: var(--accent-color);
}

.warning {
  --insight-color: var(--warning-color);
}

.danger {
  --insight-color: var(--error-color);
}

.info {
  --insight-color: var(--secondary-color);
}

.success,
.warning,
.danger,
.info {
  border-color: color-mix(in srgb, var(--insight-color) 40%, var(--border-color));
  background-color: color-mix(in srgb, var(--insight-color) 8%, var(--surface-color));
}

.success:hover,
.warning:hover,
.danger:hover,
.info:hover {
  border-color: var(--insight-color);
}

.svgEl {
  border-color: var(--insight-color, var(--primary-color));
  background-color: color-mix(
    in srgb,
    var(--insight-color, var(--primary-color)) 12%,
    var(--surface-color)
  );
  color: var(--insight-color, var(--primary-color));
}
</style>
