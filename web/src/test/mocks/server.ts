import { setupServer } from 'msw/node';
import { adminToolHandlers } from './adminToolHandlers';
import { basketHandlers } from './basketHandlers';
import { handlers } from './handlers';
import { orderHandlers } from './orderHandlers';
import { sagaParticipantHandlers } from './sagaParticipantHandlers';

export const server = setupServer(
  ...handlers,
  ...basketHandlers,
  ...orderHandlers,
  ...sagaParticipantHandlers,
  ...adminToolHandlers,
);
