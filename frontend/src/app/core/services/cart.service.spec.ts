import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { environment } from '../../../environments/environment';
import { CartResponse } from '../models/cart.models';
import { CartService } from './cart.service';

/** CUS-59. Two quick first adds by a guest each started a cart of their own, and one was lost. */
describe('CartService adds', () => {
  const url = `${environment.apiBaseUrl}/cart/items`;
  let cart: CartService;
  let http: HttpTestingController;
  const add = (productId: number) => {
    const seen = { items: 0, failed: false };
    cart.addItem({ productId, quantity: 1 }, { silent: true }).subscribe({ next: (c) => (seen.items = c.itemCount), error: () => (seen.failed = true) });
    return seen;
  };
  const next = (productId: number) => http.expectOne((r) => r.url === url && r.body.productId === productId);
  const items = (itemCount: number) => ({ items: [], itemCount }) as unknown as CartResponse;

  beforeEach(() => {
    TestBed.configureTestingModule({ providers: [provideHttpClient(), provideHttpClientTesting()] });
    cart = TestBed.inject(CartService);
    http = TestBed.inject(HttpTestingController);
  });
  afterEach(() => http.verify());

  it('sends the next add once the one before is answered', () => {
    const [first, second, third] = [add(1), add(2), add(3)];
    const one = next(1);
    http.expectNone((r) => r.body?.productId !== 1);
    one.flush(items(1));
    next(2).flush(items(2));
    next(3).flush(items(3));
    expect([first.items, second.items, third.items]).toEqual([1, 2, 3]);
    expect(cart.itemCount()).toBe(3);
  });

  it('goes on after an add that failed, and starts at once when none is waiting', () => {
    const [refused, second] = [add(1), add(2)];
    next(1).flush({ message: 'Out of stock' }, { status: 400, statusText: 'Bad Request' });
    next(2).flush(items(1));
    expect(refused.failed).toBeTrue();
    expect(second.items).toBe(1);

    add(3);
    next(3).flush(items(2));
    expect(cart.itemCount()).toBe(2);
  });
});
