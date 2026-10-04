import { expect, test } from '@playwright/test';
import { waitForFreshRateLimitWindow } from './support/bff';

// Runs right after admin/auth/basket - the densest specs (logins and full
// page loads within seconds) - so it starts on a fresh rate-limit window.
test.beforeAll(async () => {
  test.setTimeout(30_000);
  await waitForFreshRateLimitWindow();
});

test('catalog opens and shows seeded products', async ({ page }) => {
  await page.goto('/');

  await expect(page.getByRole('heading', { level: 1, name: 'Catalog' })).toBeVisible();

  const productHeadings = page.getByRole('heading', { level: 2 });
  await expect(productHeadings.first()).toBeVisible();
  await expect(productHeadings).not.toHaveCount(0);
});

test('opening a product shows its detail page', async ({ page }) => {
  await page.goto('/');

  const firstProductLink = page
    .getByRole('link')
    .filter({ has: page.getByRole('heading', { level: 2 }) })
    .first();
  const productName = await firstProductLink.getByRole('heading', { level: 2 }).textContent();

  await firstProductLink.click();

  await expect(page.getByRole('heading', { level: 1, name: productName ?? '' })).toBeVisible();
  await expect(page.getByRole('link', { name: 'Back to catalog' })).toBeVisible();
});
