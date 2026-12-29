import { HttpErrorResponse } from '@angular/common/http';
import { TestBed } from '@angular/core/testing';
import { LocaleService } from '../services/locale.service';
import { coversForms } from '../../shared/contact-floating/contact-floating.component';
import { cartLineStock, oneFewer } from './cart-line-stock';
import { cityLabel } from './city-label';
import { formatIwnDate } from './iwn-date';
import { isNotFound } from './load-failure';
import { orderLineName } from './order-line-name';
import { safeReturnUrl } from './return-url';
import { returnConditionLabel } from './status-label';
import { nextTabIndex } from './tab-keys';
import { chooseOptionValue, findVariant, optionValueState } from './variant-choice';

const option = (id: number, ...values: number[]) => ({ id, name: `o${id}`, nameAr: '', values: values.map((v) => ({ id: v, value: `v${v}`, valueAr: '' })) });
const variant = (id: number, stockQuantity: number, ...optionValueIds: number[]) => ({ id, price: 1, stockQuantity, optionValueIds });

/** CUS-08. Sizes 1 and 2, flavours 11, 12 and 13. */
describe('Choosing product options', () => {
  const product = {
    options: [option(1, 1, 2, 3), option(2, 11, 12, 13)],
    variants: [variant(100, 5, 1, 11), variant(101, 0, 1, 12), variant(102, 5, 2, 12), variant(103, 5, 2, 13), variant(104, 0, 1, 13)],
  } as unknown as Parameters<typeof chooseOptionValue>[0];

  it('moves the other option when the combination is not made', () => {
    // Size 2 has no flavour 11, so the choice must not end on nothing.
    expect(chooseOptionValue(product, { 1: 1, 2: 11 }, 1, 2)).toEqual({ 1: 2, 2: 12 });
    expect(chooseOptionValue(product, { 1: 2, 2: 13 }, 2, 11)).toEqual({ 1: 1, 2: 11 });
  });

  it('keeps a combination that is sold out, so the customer can ask for it', () => {
    expect(chooseOptionValue(product, { 1: 1, 2: 11 }, 2, 12)).toEqual({ 1: 1, 2: 12 });
  });

  it('sells a variant that leaves an option out', () => {
    // Flavour 12 on its own is in stock; with size 1 it is sold out.
    const mixed = { options: product.options, variants: [variant(100, 0, 11), variant(101, 3, 12), variant(102, 0, 1, 11), variant(103, 0, 1, 12)] } as unknown as typeof product;
    expect(findVariant(mixed, { 2: 12 })?.id).toBe(101);
    expect(optionValueState(mixed, { 2: 12 }, 2, 12)).toBe('available');
    expect(optionValueState(mixed, { 2: 12 }, 2, 11)).toBe('soldOut');
    const withSize = chooseOptionValue(mixed, { 2: 12 }, 1, 1);
    expect(withSize).toEqual({ 1: 1, 2: 12 });
    expect(chooseOptionValue(mixed, withSize, 1, 1)).toEqual({ 2: 12 });
    expect(chooseOptionValue(product, { 1: 1, 2: 11 }, 1, 1)).toEqual({ 1: 1, 2: 11 });
  });

  it('says which values are sold out and which are not made at all', () => {
    const state = (o: number, v: number) => optionValueState(product, { 1: 1, 2: 11 }, o, v);
    expect(state(2, 11)).toBe('available');
    expect(state(2, 12)).toBe('soldOut');
    expect(state(1, 2)).toBe('available');
    expect(state(1, 3)).toBe('none');
  });
});

/** CUS-16 to CUS-45. */
describe('Storefront helpers', () => {
  it('reads "not found" only from an answer that says so', () => {
    const error = (status: number) => new HttpErrorResponse({ status });
    expect([404, 400].every((s) => isNotFound(error(s)))).toBeTrue();
    expect([0, 429, 500, 503].some((s) => isNotFound(error(s)))).toBeFalse();
  });

  it('goes back only to a page of this shop', () => {
    expect(safeReturnUrl('/product/whey?x=1')).toBe('/product/whey?x=1');
    for (const bad of [null, '', 'https://evil.test', '//evil.test', '/\\evil.test', '/auth/login', '/auth', 'shop']) {
      expect(safeReturnUrl(bad)).withContext(String(bad)).toBeNull();
    }
  });

  it('tells a sold-out cart line from one that asks for too many', () => {
    const line = (quantity: number, maxQuantity: number, inStock: boolean) => ({ quantity, maxQuantity, inStock });
    expect(cartLineStock(line(1, 5, true))).toBe('ok');
    expect(cartLineStock(line(3, 0, false))).toBe('out');
    expect(cartLineStock(line(9, 2, false))).toBe('over');
    expect(oneFewer(line(9, 2, false))).toBe(2);
    expect(oneFewer(line(3, 5, true))).toBe(2);
    expect(oneFewer(line(3, 0, false))).toBe(2);
  });

  it('mirrors the left and right arrows in Arabic', () => {
    expect(nextTabIndex('ArrowRight', 0, 3, false)).toBe(1);
    expect(nextTabIndex('ArrowRight', 0, 3, true)).toBe(2);
    expect(nextTabIndex('ArrowLeft', 0, 3, true)).toBe(1);
    expect(nextTabIndex('ArrowDown', 2, 3, true)).toBe(0);
    expect(nextTabIndex('End', 0, 3, true)).toBe(2);
    expect(nextTabIndex('a', 0, 3, false)).toBeNull();
    expect(nextTabIndex('Home', -1, 3, false)).toBeNull();
  });

  it('uses the Arabic product name on an order line, and the combo name first', () => {
    expect(orderLineName('Whey', 'بروتين', {}, true)).toBe('بروتين');
    expect(orderLineName('Whey', 'بروتين', {}, false)).toBe('Whey');
    expect(orderLineName('Whey', ' ', {}, true)).toBe('Whey');
    expect(orderLineName('Whey', 'بروتين', { comboName: 'Pack', comboNameAr: 'باقة' }, true)).toBe('باقة');
    expect(orderLineName('Whey', 'بروتين', { comboName: 'Pack' }, true)).toBe('Pack');
  });

  it('names the return condition, and shows an unknown one as it is', () => {
    expect(returnConditionLabel('Damaged', (key) => key)).toBe('returnConditionDamaged');
    expect(returnConditionLabel('Odd', (key) => key)).toBe('Odd');
  });

  it('writes dates in the language of the page', () => {
    const locale = TestBed.inject(LocaleService);
    locale.setLocale('en');
    expect(formatIwnDate('2026-12-05T10:00:00', locale, 'long')).toBe('5 December 2026');
    locale.setLocale('ar');
    expect(formatIwnDate('2026-12-05T10:00:00', locale, 'date')).toContain('ديسمبر');
    expect(formatIwnDate(null, locale)).toBe('');
    expect(formatIwnDate('nonsense', locale)).toBe('');
  });

  it('keeps the contact buttons off pages with totals and fields', () => {
    for (const path of ['/cart', '/checkout', '/auth/login', '/account', '/account/orders', '/order/confirmation/5', '/orders/5/return', '/returns/2', '/services/3/checkout']) {
      expect(coversForms(path)).withContext(path).toBeTrue();
    }
    for (const path of ['/', '/shop', '/product/cart', '/services/3', '/offers', '/track']) expect(coversForms(path)).withContext(path).toBeFalse();
  });
});

/** CUS-52 */
describe('City names at checkout', () => {
  it('name the emirate only when it adds something', () => {
    expect(cityLabel({ name: 'Al Ain', emirate: 'Abu Dhabi' }, 'Al Ain')).toBe('Al Ain (Abu Dhabi)');
    expect(cityLabel({ name: 'Dubai ', emirate: 'dubai' }, 'Dubai')).toBe('Dubai');
    expect(cityLabel({ name: 'Dubai', nameAr: 'دبي', emirate: 'Dubai' }, 'دبي')).toBe('دبي');
  });
});
