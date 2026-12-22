<script lang="ts" setup>
defineOptions({ name: 'TaskCategories' })

  const props = defineProps<{
    id: number,
    text: string,
    isActive: boolean,
    canBeRemove: boolean,
  }>();

  const emit = defineEmits<{
    (e: 'clicked') : void,
    (e: 'remove', id: number) : void,
  }>();

  function buttonClicked() {
    emit('clicked');
  }

  function remove(){
    if(props.canBeRemove)
      emit('remove', props.id);
  }
</script>

<template>
  <div @click="buttonClicked" :class="props.isActive ? 'active' : '' " class="flex items-center justify-center gap-2 hover:border-[var(--text-color-light)] transition duration-200 cursor-pointer text-center px-3 py-2 text-sm bg-[var(--surface-color)] text-[var(--text-color-light)] border border-[var(--border-color)] text-nowrap rounded-full">
    <span>{{ props.text }}</span>
    <button @click="remove()" v-if="canBeRemove" :class="props.isActive ? 'active-delete' : '' " class="hover:bg-[var(--hover-light-color)] flex items-center justify-center w-[20px] h-[20px] text-[10px] rounded-full border border-[var(--text-color-light)]">
      <i class="fa-solid fa-x -translate-x-[.5px]"></i>
    </button>
  </div>
</template>

<style scoped>
  .active{
    border-color: var(--primary-color);
    color: var(--primary-color);
    background-color: var(--primary-color-light);
  }

  .active-delete{
    border-color: var(--primary-color);
  }

  .active-delete:hover{
    background-color: var(--primary-color);
    color: var(--text-color-white);
  }
</style>
