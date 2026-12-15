import path from 'node:path';
import { fileURLToPath } from 'node:url';
import { defineConfig } from 'vitest/config';
import react from '@vitejs/plugin-react';

const __dirname = path.dirname(fileURLToPath(import.meta.url));
const testsNodeModules = path.resolve(__dirname, 'node_modules');
const clientSrc = path.resolve(__dirname, '../guesswho.client/src');

export default defineConfig({
  plugins: [react()],
  resolve: {
    dedupe: ['react', 'react-dom'],
    alias: {
      '@': clientSrc,
      react: path.join(testsNodeModules, 'react'),
      'react-dom': path.join(testsNodeModules, 'react-dom'),
    },
  },
  server: {
    deps: {
      inline: [/guesswho\.client/, /@testing-library/, /react-dom/],
    },
  },
  test: {
    environment: 'jsdom',
    globals: true,
    setupFiles: ['./src/setup.js'],
    include: ['src/**/*.{test,spec}.{js,jsx,ts,tsx}'],
    coverage: {
      provider: 'v8',
      include: ['../guesswho.client/src/**/*.{js,jsx,ts,tsx}'],
    },
  },
});