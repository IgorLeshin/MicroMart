import type { Page } from '@playwright/test';
import type { User } from './bff';

// Demo user from deploy/compose/keycloak/micromart-realm.json (dev-only
// credentials, never used outside the local stacks).
export const CUSTOMER: User = { username: 'customer1', password: 'customer1-dev-only' };

// The real browser flow: SPA link -> Gateway /bff/login -> Keycloak's own
// form (default theme field ids) -> back to the SPA with the session cookie.
export async function loginInBrowser(page: Page, user: User) {
  await page.goto('/');
  await page.getByRole('link', { name: 'Log in' }).click();
  await page.locator('#username').fill(user.username);
  await page.locator('#password').fill(user.password);
  await page.locator('#kc-login').click();
  // not the username: an admin's reads 'admin1 (admin)'
  await page.getByRole('link', { name: 'Log out' }).waitFor();
}
