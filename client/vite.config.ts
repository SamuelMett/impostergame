/// <reference types="vitest/config" />
import { defineConfig } from 'vite';
import react from '@vitejs/plugin-react';

// In development the React app runs on :5173 and forwards API and SignalR calls
// to the ASP.NET Core server on :5080. `npm run build` writes straight into the
// server's wwwroot so one `dotnet run` serves everything.
const server = process.env.SPOOFED_SERVER ?? 'http://localhost:5080';

export default defineConfig({
  plugins: [react()],
  server: {
    host: true,
    port: 5173,
    proxy: {
      '/api': server,
      '/hubs': { target: server, ws: true },
    },
  },
  build: {
    outDir: '../server/Spoofed.Server/wwwroot',
    emptyOutDir: true,
  },
  test: {
    environment: 'node',
  },
});
