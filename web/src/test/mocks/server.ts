import { setupServer } from 'msw/node';
import { basketHandlers } from './basketHandlers';
import { handlers } from './handlers';

export const server = setupServer(...handlers, ...basketHandlers);
