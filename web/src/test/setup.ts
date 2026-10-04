import '@testing-library/jest-dom/vitest';
import { afterAll, afterEach, beforeAll } from 'vitest';
import { resetPriceMemory } from '../features/basket/priceMemory';
import { endCheckoutAttempt } from '../features/orders/checkoutAttempt';
import { resetAdminTools } from './mocks/adminToolHandlers';
import { resetBasket } from './mocks/basketHandlers';
import { resetOrders } from './mocks/orderHandlers';
import { resetSagaParticipants } from './mocks/sagaParticipantHandlers';
import { server } from './mocks/server';

beforeAll(() => server.listen({ onUnhandledRequest: 'error' }));
afterEach(() => {
  server.resetHandlers();
  resetBasket();
  resetPriceMemory();
  resetOrders();
  resetSagaParticipants();
  resetAdminTools();
  endCheckoutAttempt();
});
afterAll(() => server.close());
