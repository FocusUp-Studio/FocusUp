<script setup lang="ts">
import Logo from '@/components/ui/Logo.vue'

defineOptions({ name: 'AppFooter' })

const date = new Date()
</script>

<template>
  <footer class="w-full border-t border-[var(--border-color)] bg-[var(--surface-color)]">
    <div class="mx-auto w-full max-w-[1360px] px-10 max-[960px]:px-6">
      <div
        class="grid min-h-[84px] grid-cols-[1fr_auto_1fr] items-center gap-5 max-[960px]:grid-cols-1 max-[960px]:justify-items-center max-[960px]:py-6"
      >
        <!-- Logo -->
        <logo link="/"></logo>

        <!-- Links -->
        <div
          class="flex items-center justify-self-center gap-7 max-[960px]:flex-wrap max-[960px]:gap-[18px]"
        >
          <RouterLink
            to="/legal-notice"
            class="text-[14px] font-semibold text-[var(--text-color-light)] no-underline transition-colors duration-200 hover:text-[var(--text-color)]"
          >
            Impressum
          </RouterLink>
          <RouterLink
            to="/privacy-policy"
            class="text-[14px] font-semibold text-[var(--text-color-light)] no-underline transition-colors duration-200 hover:text-[var(--text-color)]"
          >
            Datenschutz
          </RouterLink>
        </div>

        <!-- Copy -->
        <div
          class="justify-self-end text-right text-[14px] font-medium text-[var(--text-color-light)] max-[960px]:justify-self-center max-[960px]:text-center"
        >
          © {{ date.getFullYear() }} FocusUp - Sanjivan & Egor
        </div>
      </div>
    </div>
  </footer>
</template>
