import { fileURLToPath } from 'node:url'
import { mergeConfig, defineConfig, configDefaults } from 'vitest/config'
import viteConfig from './vite.config.ts'

export default mergeConfig(
  viteConfig,
  defineConfig({
    test: {
      environment: 'jsdom',
      // Node CLI-script tests use node --test separately.
      exclude: [...configDefaults.exclude, 'e2e/**', 'scripts/**'],
      root: fileURLToPath(new URL('./', import.meta.url)),
      coverage: {
        provider: 'v8',
        include: ['src/**/*.{vue,ts,tsx,js,jsx}'],
        // Type declarations and test code are not application execution targets.
        // All other src files, even untouched files, enter the denominator.
        exclude: ['src/__tests__/**', 'src/**/*.spec.*', 'src/**/*.test.*', 'src/**/*.d.ts'],
        reporter: ['text', 'lcov', 'cobertura', 'json', 'json-summary'],
        reportsDirectory: './coverage',
        clean: true,
      },
    },
  }),
)
