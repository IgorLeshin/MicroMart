import { expect, test } from '@playwright/test';

// Demo users from deploy/compose/keycloak/micromart-realm.json (dev-only
// credentials, never used outside this local Compose stack).
const CUSTOMER = { username: 'customer1', password: 'customer1-dev-only' };
const ADMIN = { username: 'admin1', password: 'admin1-dev-only' };

async function login(
  page: import('@playwright/test').Page,
  user: { username: string; password: string },
) {
  await page.goto('/');
  await page.getByRole('link', { name: 'Log in' }).click();

  // Full-page redirect to Keycloak's own login form (default theme field ids).
  await page.locator('#username').fill(user.username);
  await page.locator('#password').fill(user.password);
  await page.locator('#kc-login').click();
}

test('a customer can log in via Keycloak and log out again', async ({ page }) => {
  await login(page, CUSTOMER);

  await expect(page.getByText('customer1', { exact: true })).toBeVisible();

  await page.getByRole('link', { name: 'Log out' }).click();

  await expect(page.getByRole('link', { name: 'Log in' })).toBeVisible();
});

test('an admin sees the admin marker after logging in', async ({ page }) => {
  await login(page, ADMIN);

  await expect(page.getByText('admin1 (admin)')).toBeVisible();
});
