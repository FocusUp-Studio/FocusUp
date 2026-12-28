import { fileURLToPath, URL } from 'node:url'

import { defineConfig } from 'vite'
import tailwindcss from '@tailwindcss/vite'
import vue from '@vitejs/plugin-vue'

// https://vite.dev/config/
export default defineConfig({
  plugins: [
    vue(),
    tailwindcss(),
  ],

  server: {
    host: "0.0.0.0",
    port: 5173,
    // Default Vite host validation permits localhost and IPs. Do not allow arbitrary hostnames.
  },

  // Keep fonts and images as same-origin files, matching the production CSP.
  build: { assetsInlineLimit: 0 },

  resolve: {
    alias: {
      '@': fileURLToPath(new URL('./src', import.meta.url))
    },
  },
})
