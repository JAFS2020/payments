import { defineConfig, devices } from '@playwright/test';

export default defineConfig({
  testDir: './tests/browser',
  forbidOnly: !!process.env.CI,
  reporter: 'list',
  use: { baseURL: 'http://localhost:4400/payments/' },
  projects: [
    { name: 'desktop', use: { ...devices['Desktop Chrome'], channel: 'chrome' } },
    {
      name: 'mobile',
      use: { ...devices['Pixel 7'], channel: 'chrome', viewport: { width: 360, height: 780 } },
    },
  ],
  webServer: {
    command: 'npx sirv dist/site --port 4400 --quiet',
    url: 'http://localhost:4400/payments/',
    reuseExistingServer: !process.env.CI,
  },
});
