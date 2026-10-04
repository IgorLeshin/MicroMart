import { HttpResponse, http } from 'msw';
import { authFixtures } from './mocks/handlers';
import { server } from './mocks/server';

// Overrides the default anonymous /bff/user for one test.
export function signInAs(user: keyof typeof authFixtures): void {
  server.use(http.get('*/bff/user', () => HttpResponse.json(authFixtures[user])));
}
