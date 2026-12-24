import { Injectable } from '@angular/core';

/** Compares a cart with the one that was ordered. */
export function cartContents(items: readonly { lineId: string; quantity: number }[]): string {
  return items.map((item) => `${item.lineId}x${item.quantity}`).sort().join();
}

/** What was typed on the checkout page. Kept in this tab only, so a refresh does not clear it. */
export interface CheckoutDraft {
  /** Email of the signed-in account that typed it; null for a guest. */
  account: string | null;
  name: string;
  email: string;
  phone: string;
  street: string;
  cityId: number | null;
  remoteAreaId: number | null;
  paymentMethod: string;
  saveToAccount: boolean;
  /** Email confirmed with a code, and when. */
  verifiedEmail: string | null;
  verifiedAt: number;
  /** Email that ordered before, and email that has an account. */
  knownEmail: string | null;
  accountEmail: string | null;
}

/** An order placed in this tab, for the confirmation page after a payment page. */
export interface PlacedOrder {
  orderId: number;
  accountCreated: boolean;
  accountLinked: boolean;
  /** Lets this tab ask whether the payment arrived without opening the order. */
  paymentKey?: string | null;
  /** What was in the cart, until the cart has been emptied. */
  cart?: string;
}

const DRAFT = 'iwn-checkout-draft';
const ATTEMPT = 'iwn-checkout-attempt';
const PLACED = 'iwn-checkout-placed';

@Injectable({ providedIn: 'root' })
export class CheckoutDraftService {
  save(draft: CheckoutDraft): void {
    this.write(DRAFT, draft);
  }

  load(): CheckoutDraft | null {
    return this.read<CheckoutDraft>(DRAFT);
  }

  clear(): void {
    this.remove(DRAFT);
    this.remove(ATTEMPT);
  }

  /**
   * One key per order: the server places an order with the same key once. The key is used again only
   * for the same order when the first answer never arrived (`retry`).
   */
  attempt(order: unknown): { key: string; retry: boolean } {
    const details = JSON.stringify(order);
    const last = this.read<{ key: string; details: string }>(ATTEMPT);
    if (last?.key && last.details === details) return { key: last.key, retry: true };
    const key = randomKey();
    this.write(ATTEMPT, { key, details });
    return { key, retry: false };
  }

  /** The server answered, so the next order is a new one. */
  endAttempt(): void {
    this.remove(ATTEMPT);
  }

  rememberPlaced(order: PlacedOrder): void {
    this.write(PLACED, order);
  }

  placed(orderId: number): PlacedOrder | null {
    const order = this.read<PlacedOrder>(PLACED);
    return order?.orderId === orderId ? order : null;
  }

  // Storage can be missing (server) or refused (private mode): checkout then works without a memory.
  private read<T>(key: string): T | null {
    try {
      return JSON.parse(sessionStorage.getItem(key) ?? 'null') as T | null;
    } catch {
      return null;
    }
  }

  private write(key: string, value: unknown): void {
    try {
      sessionStorage.setItem(key, JSON.stringify(value));
    } catch {
      // See read().
    }
  }

  private remove(key: string): void {
    try {
      sessionStorage.removeItem(key);
    } catch {
      // See read().
    }
  }
}

function randomKey(): string {
  return Array.from(crypto.getRandomValues(new Uint8Array(16)), (byte) => byte.toString(16).padStart(2, '0')).join('');
}
