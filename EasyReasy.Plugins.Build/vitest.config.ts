import { defineConfig } from 'vitest/config';

export default defineConfig({
  test: {
    include: ['test/**/*.test.ts'],
    // Builds are slow on a busy machine.
    testTimeout: 120_000,
  },
});
