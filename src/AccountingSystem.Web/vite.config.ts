import { defineConfig } from 'vite'

export default defineConfig({
  server: { host: '127.0.0.1', proxy: { '/api': { target: 'http://127.0.0.1:5187', changeOrigin: true } } },
  build: { outDir: '../AccountingSystem.API/wwwroot', emptyOutDir: true },
})
