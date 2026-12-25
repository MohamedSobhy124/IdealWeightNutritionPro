import { InjectionToken } from '@angular/core';

/**
 * The HTTP status of the page being rendered. Only the Node server provides it (server.ts), so ask for
 * it as optional. No default here: a root default would hide the one the server gives.
 */
export const PAGE_STATUS = new InjectionToken<{ code: number }>('PAGE_STATUS');
