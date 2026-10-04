import '@testing-library/jest-dom/vitest';
import { afterAll, afterEach, beforeAll } from 'vitest';
import { resetPriceMemory } from '../features/basket/priceMemory';
import { resetBasket } from './mocks/basketHandlers';
import { server } from './mocks/server';

beforeAll(() => server.listen({ onUnhandledRequest: 'error' }));
afterEach(() => {
  server.resetHandlers();
  resetBasket();
  resetPriceMemory();
});
afterAll(() => server.close());
