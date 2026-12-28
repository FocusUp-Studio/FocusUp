<script lang="ts" setup>
import SafeBadgeIcon from '@/components/ui/SafeBadgeIcon.vue'

defineOptions({ name: 'AppBadges' })

  const props = defineProps<{
    checked: boolean,
    name: string,
    svg: string,
    colorHex: string,
    svgColorHex: string,
  }>();
</script>

<template>
  <div :class="checked ? 'checked lift-hover' : 'unchecked' " class="badge text-center flex flex-col gap-2 justify-center items-center rounded-ls border-2 border-[var(--border-color)]">
    <div class="flex justify-center items-center w-[45px] h-[45px] p-2 bg-[var(--primary-color-light)] text-[var(--primary-color)] rounded-lg">
      <SafeBadgeIcon :markup="svg" />
    </div>
    <span class="font-semibold text-sm">{{ props.name }}</span>
  </div>
</template>

<style scoped>
  .badge{
    border-radius: var(--radius-xl);
    padding: calc(var(--spacing) * 5) calc(var(--spacing) * 5);
    box-shadow: var(--shadow-lg);
    background: var(--surface-color);
  }

  .checked{
    cursor: pointer;
  }

  .unchecked{
    background-color: var(--hover-light-color);
    box-shadow: none;
  }

  .unchecked div{
    background-color: var(--border-color);
  }

  .unchecked span, .unchecked div{
    color: var(--text-color-light);
  }

</style>
