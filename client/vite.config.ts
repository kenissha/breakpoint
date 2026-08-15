import { defineConfig } from 'vite'
import react from '@vitejs/plugin-react'

// https://vite.dev/config/
export default defineConfig({
  plugins: [react()],
  server: {
    port: 5173,
    proxy: {
      // Same-origin during development, so the SSE assessment stream needs no CORS dance.
      '/api': {
        target: 'http://localhost:5057',
        changeOrigin: true,
      },
    },
  },
})
