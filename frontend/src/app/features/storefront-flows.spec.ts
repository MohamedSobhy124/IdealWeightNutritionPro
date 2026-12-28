import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, TestRequest, provideHttpClientTesting } from '@angular/common/http/testing';
import { Component, Type, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { Router, provideRouter } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';
import { CartItem } from '../core/models/cart.models';
import { AuthService } from '../core/services/auth.service';
import { CartService } from '../core/services/cart.service';
import { LocaleService } from '../core/services/locale.service';
import { WishlistService } from '../core/services/wishlist.service';
import { UiModalComponent, UiToastService } from '../shared/ui';
import { MyOrdersComponent } from './account/my-orders.component';
import { LoginComponent } from './auth/login.component';
import { RegisterComponent } from './auth/register.component';
import { CartDrawerComponent } from './cart/cart-drawer.component';
import { CartPageComponent } from './cart/cart-page.component';
import { CheckoutSummaryComponent } from './checkout/checkout-summary.component';
import { ProductBoughtTogetherComponent } from './catalogue/product-bought-together.component';
import { ProductDetailComponent } from './catalogue/product-detail.component';
import { ShopPageComponent } from './catalogue/shop-page.component';
import { HomePageComponent } from './home/home-page.component';
import { OrderTrackingComponent } from './orders/order-tracking.component';
import { OffersPageComponent } from './promotions/offers-page.component';
import { ServiceDetailComponent } from './services/service-detail.component';

@Component({ standalone: true, template: '' })
class BlankComponent {}

let http: HttpTestingController;
let harness: RouterTestingHarness;

async function setUp() {
  TestBed.configureTestingModule({
    providers: [
      provideRouter([
        { path: 'shop', component: ShopPageComponent },
        { path: 'offers', component: OffersPageComponent },
        { path: 'orders', component: MyOrdersComponent },
        { path: 'track', component: OrderTrackingComponent },
        { path: 'home', component: HomePageComponent },
        { path: 'cart', component: CartPageComponent },
        { path: 'product/:slug', component: ProductDetailComponent },
        { path: 'services/:id', component: ServiceDetailComponent },
        { path: 'auth/login', component: LoginComponent },
        { path: 'auth/register', component: RegisterComponent },
        { path: '**', component: BlankComponent },
      ]),
      provideHttpClient(),
      provideHttpClientTesting(),
    ],
  });
  // The page head is shared by all tests.
  document.querySelector('meta[name="robots"]')?.remove();
  TestBed.inject(LocaleService).setLocale('en');
  http = TestBed.inject(HttpTestingController);
  harness = await RouterTestingHarness.create();
}

const open = <T>(url: string, type: Type<T>) => harness.navigateByUrl(url, type);
const waiting = (path: string): TestRequest[] => http.match((r) => new URL(r.urlWithParams, location.origin).pathname.endsWith(path)).filter((r) => !r.cancelled);
const answer = (path: string, body: object | null) => waiting(path).forEach((r) => r.flush(body));
const fail = (path: string, status: number) =>
  waiting(path).forEach((r) => (status ? r.flush({ message: 'x' }, { status, statusText: 'x' }) : r.error(new ProgressEvent('error'))));
const page = () => {
  harness.detectChanges();
  return harness.routeNativeElement as HTMLElement;
};
const toasts = () => TestBed.inject(UiToastService).toasts().map((t) => t.message);
const noindex = () => document.querySelector('meta[name="robots"]')?.getAttribute('content')?.includes('noindex') ?? false;
const button = (label: string, root: HTMLElement = page()) => [...root.querySelectorAll('button')].find((b) => b.textContent!.includes(label))!;

const cartItem = (lineId: string, extra: Partial<CartItem> = {}): CartItem => ({
  lineId, productId: 1, title: lineId, titleAr: 'س', slug: lineId, imageUrl: '', quantity: 1, unitPrice: 10, lineTotal: 10, inStock: true, maxQuantity: 5, ...extra,
});
const cart = (...items: CartItem[]) => ({ items, itemCount: items.length, subtotal: 10, discount: 0, total: 10 });

const productBody = (id: number, slug: string) => ({
  id, slug, title: `Product ${id}`, titleAr: '', description: '', descriptionAr: '', price: 10, listPrice: 10, inStock: true, stockQuantity: 5,
  productType: 'Simple', imageUrls: [], isNew: false, isTrending: false, options: [], variants: [],
});

describe('Pages that could not be loaded', () => {
  beforeEach(setUp);

  /** CUS-16. */
  it('orders say so and try again, instead of "no orders"', async () => {
    await open('/orders', MyOrdersComponent);
    fail('/orders', 503);
    expect(page().textContent).toContain('We could not load this');

    button('Try again').click();
    answer('/orders', []);
    expect(page().textContent).not.toContain('We could not load this');
  });

  it('offers show what did arrive, and offer to load the rest', async () => {
    const offers = await open('/offers', OffersPageComponent);
    const send = (combosFail: boolean) => {
      waiting('/discounted-products').forEach((r) => r.flush([]));
      answer('/flash-sales', [{ id: 1, name: 'Sale', endDate: '2030-01-01T00:00:00', productCount: 1 }]);
      http.match((r) => r.url.includes('/flash-sales')).forEach((r) => r.flush([]));
      http.match((r) => r.url.includes('/combo')).forEach((r) => (combosFail ? r.flush(null, { status: 500, statusText: 'x' }) : r.flush([])));
      http.match((r) => r.url.includes('/products')).forEach((r) => r.flush([]));
    };
    send(true);
    expect(offers.activeTab()).toBe('flash');
    expect(page().textContent).toContain('We could not load this');

    offers.load();
    send(false);
    expect(page().textContent).not.toContain('We could not load this');
  });

  /** CUS-17. */
  it('a product is "not found" only when the shop says so', async () => {
    await open('/product/a', ProductDetailComponent);
    fail('/products/a', 0);
    expect(page().textContent).toContain('We could not load this');
    expect(noindex()).toBeFalse();

    button('Try again').click();
    fail('/products/a', 404);
    expect(page().textContent).toContain('Product not found');
    expect(noindex()).toBeTrue();
  });

  /** CUS-18. */
  it('a product that answers late does not replace the one on screen', async () => {
    const product = await open('/product/a', ProductDetailComponent);
    const late = waiting('/products/a')[0];
    await harness.navigateByUrl('/product/b');
    expect(late.cancelled).toBeTrue();
    answer('/products/b', productBody(2, 'b'));
    expect(product.product()?.id).toBe(2);
  });

  it('the shop shows the last filter that was chosen', async () => {
    await open('/shop?search=a', ShopPageComponent);
    const first = waiting('/products')[0];
    await harness.navigateByUrl('/shop?search=b');
    expect(first.cancelled).toBeTrue();
    expect(waiting('/products').map((r) => r.request.params.get('search'))).toEqual(['b']);
  });

  it('a service can be tried again after a failure', async () => {
    const service = await open('/services/4', ServiceDetailComponent);
    fail('/services/4', 500);
    expect(service.failed()).toBeTrue();
    expect(service.error()).toBeNull();
  });
});

describe('Toasts', () => {
  it('several failures with the same words make one toast', () => {
    const toast = TestBed.inject(UiToastService);
    for (let i = 0; i < 3; i++) toast.error('Server down');
    toast.error('Other');
    toast.success('Cleared', { actionLabel: 'Undo', action: () => undefined });
    toast.success('Cleared', { actionLabel: 'Undo', action: () => undefined });
    expect(toasts()).toEqual(['Server down', 'Other', 'Cleared', 'Cleared']);
  });
});

describe('Cart', () => {
  beforeEach(setUp);

  /** CUS-20. */
  it('cannot be checked out while a line is sold out, and says which', async () => {
    await open('/cart', CartPageComponent);
    answer('/cart', cart(cartItem('fine'), cartItem('gone', { inStock: false, maxQuantity: 0 }), cartItem('few', { inStock: false, quantity: 4, maxQuantity: 2 })));
    expect(page().textContent).toContain('Out of stock');
    expect(page().textContent).toContain('Only 2 left');
    expect(page().querySelector('a[href="/checkout"]')).toBeNull();

    (page().querySelectorAll('.cart-stepper__btn')[4] as HTMLElement).click();
    const change = waiting('/cart/items/few')[0];
    expect(change.request.body).toEqual({ quantity: 2 });
    change.flush(cart(cartItem('fine')));
    expect(page().querySelector('a[href="/checkout"]')).not.toBeNull();
  });

  it('says when a change did not work', async () => {
    await open('/cart', CartPageComponent);
    answer('/cart', cart(cartItem('a')));
    page();
    (page().querySelector('.cart-line__remove') as HTMLElement).click();
    fail('/cart/items/a', 0);
    expect(toasts().length).toBe(1);
    expect(page().textContent).toContain('a');
  });

  it('puts everything back after "clear", with the promo code', async () => {
    await open('/cart', CartPageComponent);
    answer('/cart', { ...cart(cartItem('a'), cartItem('b', { comboOfferId: 9 })), appliedPromo: { id: 1, code: 'TEN', description: '', discountAmount: 1 } });
    page();
    button('Clear cart').click();
    answer('/cart', cart());
    const undo = TestBed.inject(UiToastService).toasts()[0];
    expect(undo.actionLabel).toBe('Undo');
    undo.action!();

    const first = waiting('/cart/items');
    expect(first.length).withContext('one at a time').toBe(1);
    first[0].flush(cart(cartItem('a')));
    const second = waiting('/cart/items')[0];
    expect(second.request.body.comboOfferId).toBe(9);
    second.flush(cart(cartItem('a'), cartItem('b')));
    const promo = waiting('/cart/promo')[0];
    expect(promo.request.body).toEqual({ code: 'TEN' });
    promo.flush(cart(cartItem('a'), cartItem('b')));
    expect(page().querySelectorAll('.cart-line').length).toBe(2);
  });

  /** CUS-21. */
  it('the drawer loads a missing cart, tries again and links combos to the combo', () => {
    const fixture = TestBed.createComponent(CartDrawerComponent);
    const root = fixture.nativeElement as HTMLElement;
    TestBed.inject(CartService).openDrawer();
    fixture.detectChanges();
    fail('/cart', 503);
    fixture.detectChanges();
    expect(root.textContent).toContain('We could not load this');
    expect(root.textContent).not.toContain('empty');

    button('Try again', root).click();
    answer('/cart', cart(cartItem('pack', { comboOfferId: 9 }), cartItem('gone', { inStock: false, maxQuantity: 0 })));
    fixture.detectChanges();
    expect(root.querySelector('.cd__name')?.getAttribute('href')).toBe('/combos/9');
    expect(root.querySelector('a[href="/checkout"]')).toBeNull();
    fixture.destroy();
  });
});

/** CUS-50. The same product can be in the cart twice, with two options. */
describe('The new shop look', () => {
  beforeEach(setUp);

  const listItem = (id: number, extra: object = {}) => ({
    id, slug: `p${id}`, title: `Product ${id}`, titleAr: `منتج ${id}`, price: 100, listPrice: 100, inStock: true, stockQuantity: 5,
    productType: 'Simple', imageUrl: `/p${id}.webp`, isNew: false, isTrending: false, ...extra,
  });

  it('the cart suggests popular products that are not in it, and adding one updates the cart', async () => {
    await open('/cart', CartPageComponent);
    answer('/cart', { ...cart(cartItem('a')), freeDelivery: { available: true, threshold: 200, qualifies: false, amountRemaining: 190 } });
    answer('/flash-sales/product-prices', []);
    answer('/products', { items: [listItem(1), listItem(2)], totalCount: 2, page: 1, pageSize: 16 });
    const more = () => page().querySelector('.cart-more')!;
    expect(more().textContent).toContain('Add these to reach free delivery');
    expect(more().querySelectorAll('ui-product-card').length).withContext('product 1 is in the cart').toBe(1);

    (more().querySelector('.product-card__add') as HTMLElement).click();
    const added = waiting('/cart/items')[0];
    expect(added.request.body.productId).toBe(2);
    added.flush(cart(cartItem('a'), cartItem('b', { productId: 2 })));
    expect(page().querySelectorAll('.cart-line').length).toBe(2);
    expect(page().querySelector('.cart-more')).toBeNull();
  });

  it('the cart stays complete when the suggestions cannot be loaded', async () => {
    await open('/cart', CartPageComponent);
    answer('/cart', cart(cartItem('a')));
    fail('/products', 500);
    expect(page().querySelectorAll('.cart-line').length).toBe(1);
    expect(page().querySelector('.cart-more')).toBeNull();
  });

  it('the product page names the end of a sale only when it can only be that sale', async () => {
    const sale = (id: number) => ({ id, name: 'S', endDate: '2099-01-01T00:00:00Z', productCount: 1 });
    for (const [sales, known] of [[[sale(1)], true], [[sale(1), sale(2)], false]] as const) {
      const product = await open(`/product/x${sales.length}`, ProductDetailComponent);
      answer(`/products/x${sales.length}`, productBody(7, `x${sales.length}`));
      answer('/flash-sales/product-prices', [{ productId: 7, flashSalePrice: 5 }]);
      answer('/flash-sales', [...sales]);
      expect(product.saleEndsAt() !== null).withContext(`${sales.length} sales`).toBe(known);
      expect(!!page().querySelector('.pd-flash app-flash-sale-countdown')).toBe(known);
      await harness.navigateByUrl('/elsewhere');
    }
  });

  it('a flavour shows the photo of its own variant', async () => {
    await open('/product/v', ProductDetailComponent);
    answer('/products/v', {
      ...productBody(8, 'v'), productType: 'Variable',
      options: [{ id: 1, name: 'Flavour', nameAr: '', values: [{ id: 11, value: 'Mint', valueAr: '' }, { id: 12, value: 'Plain', valueAr: '' }] }],
      variants: [{ id: 1, price: 10, stockQuantity: 1, imageUrl: '/mint.webp', optionValueIds: [11] }, { id: 2, price: 10, stockQuantity: 1, optionValueIds: [12] }],
    });
    const chips = [...page().querySelectorAll('.product-option-chip')];
    expect(chips.map((chip) => !!chip.querySelector('img'))).toEqual([true, false]);
  });

  it('the home page builds its boxes and tiles from what the shop has', async () => {
    const home = await open('/home', HomePageComponent);
    const snacks = { id: 3, name: 'Healthy Foods', nameAr: 'أغذية' };
    home.categories.set([snacks]);
    home.categorySections.set([
      { category: snacks, products: [listItem(1, { price: 40, listPrice: 40 }), listItem(2, { price: 6, listPrice: 6 }), listItem(3, { price: 90, listPrice: 100 }), listItem(4), listItem(5, { price: 1, listPrice: 1, inStock: false })] },
      { category: { id: 4, name: 'Small', nameAr: '' }, products: [listItem(6), listItem(7)] },
    ] as never);
    expect(home.dealBoxes().map((box) => box.id)).withContext('only full boxes').toEqual(['c3']);
    expect(home.dealBoxes()[0].items.map((item) => item.discount)).toEqual([0, 0, 10, 0]);
    expect(home.dealBoxes()[0].items.map((item) => item.was)).withContext('old price only with a discount').toEqual([0, 0, 100, 0]);
    harness.detectChanges();
    const names = [...page().querySelectorAll('.db__name')].map((el) => el.textContent);
    expect(names).withContext('names are on the tiles').toEqual(['Product 1', 'Product 2', 'Product 3', 'Product 4']);
    const tile = home.promoTiles().find((x) => x.id === 'snacks')!;
    expect(tile.lead).withContext('the sold-out one is cheaper').toContain('6.00');

    home.bestSellers.set([listItem(1), listItem(2), listItem(3), listItem(4), listItem(9, { price: 150 })] as never);
    const budget = home.dealBoxes().find((box) => box.id === 'budget')!;
    expect(budget.params).toEqual({ maxPrice: '150' });
    expect(budget.items.map((item) => item.slug)).toEqual(['p1', 'p2', 'p3', 'p4']);

    expect(home.promoTiles().at(-1)!.id).withContext('no WhatsApp number').toBe('finder');
    home.whatsapp.set({ enabled: true, phoneNumber: '+971 50 000 0000', defaultMessage: 'Hi', defaultMessageAr: '' });
    expect(home.promoTiles().at(-1)!.href).toContain('wa.me/971500000000');
  });
});

describe('The chosen option', () => {
  beforeEach(setUp);
  const lines = () => cart(
    cartItem('whey', { variantName: 'Flavour: Chocolate', variantNameAr: 'النكهة: شوكولاتة' }),
    cartItem('bar', { variantName: 'Size: 60 g' }),
    cartItem('plain'),
  );
  const options = (root: HTMLElement, selector: string) => [...root.querySelectorAll(selector)].map((e) => e.textContent!.trim());

  it('is in the drawer, the cart and the checkout, in both languages', async () => {
    await open('/cart', CartPageComponent);
    answer('/cart', lines());
    const drawer = TestBed.createComponent(CartDrawerComponent);
    TestBed.inject(CartService).openDrawer();
    const summary = TestBed.createComponent(CheckoutSummaryComponent);
    const inputs = { items: lines().items, quote: null, subtotal: 10, discount: 0, promoCode: null, total: 10, totalLabel: 'Total', shippingPending: '' };
    for (const [name, value] of Object.entries(inputs)) summary.componentRef.setInput(name, value);

    for (const [language, chocolate] of [['en', 'Flavour: Chocolate'], ['ar', 'النكهة: شوكولاتة']] as const) {
      TestBed.inject(LocaleService).setLocale(language);
      drawer.detectChanges();
      summary.detectChanges();
      const expected = [chocolate, 'Size: 60 g'];
      expect(options(page(), '.cart-line__option')).toEqual(expected);
      expect(options(drawer.nativeElement, '.cd__option')).toEqual(expected);
      expect(options(summary.nativeElement, '.co-item__option')).toEqual(expected);
      expect(page().querySelector('.cart-line__remove')!.getAttribute('aria-label')).toContain(`(${chocolate})`);
      expect(drawer.nativeElement.querySelector('.cd__remove').getAttribute('aria-label')).toContain(`(${chocolate})`);
    }
    drawer.destroy();
  });
});

describe('Adding several things', () => {
  beforeEach(setUp);

  /** CUS-23. */
  it('order again adds the combo itself and names what was left out', async () => {
    await open('/orders', MyOrdersComponent);
    answer('/orders', []);
    const orders = harness.routeDebugElement!.componentInstance as MyOrdersComponent;
    orders.orderAgain({ id: 5 } as never);
    answer('/orders/5', {
      id: 5,
      items: [
        { productId: 1, title: 'Whey', quantity: 2, comboOfferId: 9, comboName: 'Pack', productVariantId: 3 },
        { productId: 2, title: 'Bar', quantity: 1, productVariantId: 4, variantName: 'Size: 60 g' },
      ],
    });
    const combo = waiting('/cart/items')[0];
    expect(combo.request.body).toEqual({ productId: 1, quantity: 2, productVariantId: undefined, comboOfferId: 9 });
    combo.flush(cart(cartItem('a')));
    fail('/cart/items', 400);
    expect(toasts()).toEqual(['Added 1 items to your cart. Not added: Bar (Size: 60 g)']);
  });

  /** CUS-32. */
  it('bought together goes on after a failure and does not add twice', () => {
    const fixture = TestBed.createComponent(ProductBoughtTogetherComponent);
    fixture.componentRef.setInput('main', { id: 1, variantId: null, title: 'Main', imageUrl: '', price: 1, addable: true });
    fixture.componentRef.setInput('items', [2, 3].map((id) => ({ id, title: `Item ${id}`, productType: 'Simple', price: 1, inStock: true })));
    const ids = () => {
      const [request] = waiting('/cart/items');
      return { id: request.request.body.productId as number, request };
    };
    const step = (id: number, ok: boolean) => {
      const next = ids();
      expect(next.id).toBe(id);
      if (ok) next.request.flush(cart(cartItem('a')));
      else next.request.flush({ message: 'Out of stock' }, { status: 400, statusText: 'x' });
    };
    fixture.componentInstance.addAll();
    step(1, true);
    step(2, false);
    step(3, true);
    expect(toasts()).toEqual(['Not added: Item 2. The other items are in your cart.']);

    fixture.componentInstance.addAll();
    step(2, true);
    expect(waiting('/cart/items').length).toBe(0);
    expect(fixture.componentInstance.busy()).toBeFalse();
  });
});

describe('Order link', () => {
  beforeEach(setUp);

  /** CUS-25. */
  it('starts empty and does not say "sent" when nothing was sent', async () => {
    const track = await open('/track', OrderTrackingComponent);
    expect((page().querySelector('input[type="number"]') as HTMLInputElement).value).toBe('');
    track.form.setValue({ orderId: 5, email: 'a@example.test' });
    for (const status of [0, 503]) {
      track.submit();
      fail('/orders/track', status);
      expect(track.sent()).toBeFalse();
      expect(track.error()).toContain('Could not send the link');
    }
    track.submit();
    answer('/orders/track', { message: 'x' });
    expect(track.sent()).toBeTrue();
  });
});

describe('Signing in', () => {
  beforeEach(setUp);
  afterEach(() => sessionStorage.clear());

  /** CUS-19. */
  it('the heart leads to the sign-in page and back', async () => {
    await open('/shop?search=a', ShopPageComponent);
    expect(TestBed.inject(WishlistService).requireSignIn()).toBeFalse();
    await harness.fixture.whenStable();
    expect(TestBed.inject(Router).url).toBe('/auth/login?returnUrl=%2Fshop%3Fsearch%3Da');
  });

  /** CUS-26. */
  it('keeps the way back between the two pages and through Google', async () => {
    const login = await open('/auth/login?returnUrl=%2Fcart', LoginComponent);
    const google = spyOn(TestBed.inject(AuthService), 'loginWithGoogle');
    (page().querySelector('.ap-google') as HTMLElement).click();
    expect(google.calls.mostRecent().args as unknown[]).toEqual(['/cart']);
    expect(page().querySelector('.ap-switch a')?.getAttribute('href')).toBe('/auth/register?returnUrl=%2Fcart');
    expect(login.returnUrl).toBe('/cart');

    await open('/auth/register?returnUrl=%2Fcart', RegisterComponent);
    expect(page().querySelector('.ap-switch a')?.getAttribute('href')).toBe('/auth/login?returnUrl=%2Fcart');
  });

  it('finds the way back again when Google sign-in failed', async () => {
    sessionStorage.setItem('iwn.google.return', '/cart');
    const login = await open('/auth/login?error=google', LoginComponent);
    expect(login.returnUrl).toBe('/cart');
  });

  /** CUS-27. */
  it('says what is wrong instead of a dead button, and accepts an old short password', async () => {
    const login = await open('/auth/login', LoginComponent);
    expect((page().querySelector('.ap-submit') as HTMLButtonElement).disabled).toBeFalse();
    login.submit();
    expect(page().textContent).toContain('This field is required.');
    login.form.setValue({ email: 'a@example.test', password: 'short' });
    login.submit();
    expect(waiting('/auth/login').length).toBe(1);
  });

  it('asks for a new code when the email is changed after checking it', async () => {
    const register = await open('/auth/register', RegisterComponent);
    const email = register.form.controls.email;
    register.form.patchValue({ fullName: 'A', email: 'a@example.test', password: 'weakpass' });
    register.sendOtp();
    http.match((r) => r.url.includes('otp')).forEach((r) => r.flush({}));
    register.otp = '123456';
    register.verifyOtpCode();
    http.match((r) => r.url.includes('otp')).forEach((r) => r.flush({}));
    expect(register.emailVerified()).toBeTrue();
    email.setValue('a@example.test ');
    expect(register.emailVerified()).withContext('a space is not another address').toBeTrue();

    register.submit();
    expect(page().textContent).toContain('needs at least 8 characters');
    email.setValue('b@example.test');
    register.form.controls.password.setValue('Strong123');
    register.submit();
    expect(register.emailVerified()).toBeFalse();
    expect(register.error()).toContain('verify your email');
    expect(waiting('/auth/register').length).toBe(0);
  });
});

@Component({
  standalone: true,
  imports: [UiModalComponent],
  template: `<button id="opener" (click)="open.set(true)">x</button><ui-modal [open]="open()" heading="h" (closed)="open.set(false)"><input id="inside" /></ui-modal>`,
})
class ModalHostComponent {
  readonly open = signal(false);
}

describe('Keyboard', () => {
  beforeEach(setUp);

  /** CUS-29. */
  it('a dialog takes the focus and gives it back', async () => {
    const fixture = TestBed.createComponent(ModalHostComponent);
    document.body.appendChild(fixture.nativeElement);
    fixture.detectChanges();
    const opener = document.getElementById('opener')!;
    const settle = async () => {
      fixture.detectChanges();
      await new Promise((resolve) => setTimeout(resolve, 30));
    };
    opener.focus();
    opener.click();
    await settle();
    const dialog = document.querySelector('[role="dialog"]')!;
    expect(dialog.contains(document.activeElement)).toBeTrue();

    (document.activeElement as HTMLElement).dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape', bubbles: true }));
    await settle();
    expect(document.activeElement).toBe(opener);
    fixture.destroy();
  });

  it('a dialog that is open from the start takes the focus too', async () => {
    const fixture = TestBed.createComponent(ModalHostComponent);
    document.body.appendChild(fixture.nativeElement);
    fixture.componentInstance.open.set(true);
    fixture.detectChanges();
    TestBed.flushEffects();
    await new Promise((resolve) => setTimeout(resolve, 30));
    expect(document.querySelector('[role="dialog"]')!.contains(document.activeElement)).toBeTrue();
    fixture.destroy();
  });

  /** CUS-38. */
  it('the left arrow goes to the next tab in Arabic', async () => {
    TestBed.inject(LocaleService).setLocale('ar');
    const offers = await open('/offers', OffersPageComponent);
    answer('/discounted-products', [{ ...productBody(1, 'a'), price: 5 }]);
    answer('/flash-sales', [{ id: 1, name: 'Sale', endDate: '2030-01-01T00:00:00', productCount: 1 }]);
    http.match((r) => r.url.includes('/combo')).forEach((r) => r.flush([{ id: 1, name: 'Combo', comboPrice: 5, originalPrice: 10 }]));
    http.match(() => true).filter((r) => !r.cancelled).forEach((r) => r.flush([]));
    const press = (key: string) => page().querySelector('[role="tablist"]')!.dispatchEvent(new KeyboardEvent('keydown', { key }));
    expect(offers.tabs().map((tab) => tab.id)).toEqual(['discounted', 'flash', 'combo']);
    expect(offers.activeTab()).toBe('discounted');

    press('ArrowLeft');
    expect(offers.activeTab()).toBe('flash');
    press('ArrowRight');
    press('ArrowRight');
    expect(offers.activeTab()).toBe('combo');
  });
});
