import { defineConfig, mergeConfig } from 'vite'
import config from './vite.config.ts'

export default mergeConfig(config, defineConfig({
  server: {
    proxy: {
      '/api': { target: 'http://localhost:5167', changeOrigin: true },
      '/uploads': { target: 'http://localhost:5167', changeOrigin: true },
    },
  },
}))
