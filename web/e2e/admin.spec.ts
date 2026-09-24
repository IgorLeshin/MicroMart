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

test('an admin can create, edit and hide a product, visible immediately in the public catalog', async ({
  page,
}) => {
  await login(page, ADMIN);
  const productName = `E2E Widget ${Date.now()}`;

  await page.getByRole('link', { name: 'Admin' }).click();
  await expect(page.getByRole('heading', { name: 'Manage products' })).toBeVisible();

  await page.getByRole('link', { name: 'New product' }).click();
  await page.getByLabel('Name').fill(productName);
  await page.getByLabel('Description').fill('Created by the admin E2E test.');
  await page.getByLabel('Price').fill('9.99');
  await page.getByLabel('Image URL').fill('https://example.test/e2e-widget.jpg');
  await page.getByLabel('Category').selectOption({ index: 1 });
  await page.getByRole('button', { name: 'Create product' }).click();

  await expect(page.getByRole('heading', { name: 'Manage products' })).toBeVisible();
  await expect(page.getByText(productName)).toBeVisible();

  // The public catalog is the actual FR-CAT-01 listing, not the admin page
  // - this is the assertion that a create really lands in the same store
  // customers read from, not just that the admin form round-trips.
  await page.goto('/');
  await expect(page.getByText(productName)).toBeVisible();

  // Edit
  await page.goto('/admin/products');
  const row = page.locator('tr', { hasText: productName });
  await row.getByRole('link', { name: 'Edit' }).click();
  const updatedName = `${productName} (updated)`;
  await expect(page.getByLabel('Name')).toHaveValue(productName);
  await page.getByLabel('Name').fill(updatedName);
  await page.getByRole('button', { name: 'Save changes' }).click();
  await expect(page.getByText(updatedName)).toBeVisible();

  // Hide - disappears from the admin list (only-visible-products listing)
  // and from the public catalog.
  await page.locator('tr', { hasText: updatedName }).getByRole('button', { name: 'Hide' }).click();
  await expect(page.getByText(updatedName)).not.toBeVisible();

  await page.goto('/');
  await expect(page.getByText(updatedName)).not.toBeVisible();
});

test('a customer sees no admin link and is denied direct access to the admin section', async ({
  page,
}) => {
  await login(page, CUSTOMER);

  await expect(page.getByRole('link', { name: 'Admin' })).toHaveCount(0);

  await page.goto('/admin/products');
  await expect(page.getByText('Admin access required.')).toBeVisible();
});
