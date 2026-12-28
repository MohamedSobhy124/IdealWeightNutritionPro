import { HttpClient, HttpErrorResponse, provideHttpClient, withInterceptors } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { firstValueFrom } from 'rxjs';
import { LocaleService } from '../services/locale.service';
import { translateApiMessageToArabic } from '../i18n/api-messages';
import { UI } from '../i18n/ui-text';
import { apiErrorMessage } from '../utils/api-error';
import { localeInterceptor } from './locale.interceptor';

describe('localeInterceptor', () => {
  let http: HttpClient;
  let server: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [provideHttpClient(withInterceptors([localeInterceptor])), provideHttpClientTesting()],
    });
    http = TestBed.inject(HttpClient);
    server = TestBed.inject(HttpTestingController);
    TestBed.inject(LocaleService).setLocale('ar');
  });

  afterEach(() => TestBed.inject(LocaleService).setLocale('ar'));

  function get(body: object, status = 200) {
    const reply = firstValueFrom(http.get<Record<string, unknown>>('/x')).catch((error: HttpErrorResponse) => error);
    server.expectOne('/x').flush(body, { status, statusText: 'x' });
    return reply;
  }

  const limit = 'These options make 240 variants. The limit is 200. Remove some values first.';

  it('shows a known message in Arabic', async () => {
    const reply = (await get({ message: limit, id: 7 })) as Record<string, unknown>;
    expect(reply['message']).toContain('240');
    expect(reply['message']).toMatch(/[\u0600-\u06ff]/);
    expect(reply['id']).toBe(7);
  });

  it('shows known errors in Arabic and keeps the status', async () => {
    const reply = (await get({ message: limit, errors: { generalErrors: [limit, 'Something new.'] } }, 400)) as HttpErrorResponse;
    expect(reply.status).toBe(400);
    expect(reply.error.errors.generalErrors[0]).toMatch(/[\u0600-\u06ff]/);
    expect(reply.error.errors.generalErrors[1]).toBe('Something new.');
    expect(apiErrorMessage(reply, '')).toMatch(/[\u0600-\u06ff]/);
  });

  it('shows what the API said, but its own words for an unexpected error or no answer', () => {
    const failed = (status: number, error: unknown) => new HttpErrorResponse({ status, error });
    expect(apiErrorMessage(failed(400, { message: 'Name is required.' }), 'fallback')).toBe('Name is required.');
    expect(apiErrorMessage(failed(503, { message: 'The email was not sent.' }), 'fallback')).toBe('The email was not sent.');
    expect(apiErrorMessage(failed(500, { message: 'An unexpected error occurred.', reference: 'A1B2C3D4' }), 'fallback')).toBe('fallback');
    for (const nothing of [failed(0, new TypeError('Failed to fetch')), failed(502, '<html>'), failed(403, null), new Error('x')]) {
      expect(apiErrorMessage(nothing, 'fallback')).toBe('fallback');
    }
  });

  it('names the field in Arabic in the limits of a form', () => {
    expect(translateApiMessageToArabic('Arabic title must be 500 characters or less.')).toBe('الحد الأقصى لخانة «العنوان بالعربية» هو 500 حرف.');
    expect(translateApiMessageToArabic('Promo code must be 50 characters or less.')).toBe('الحد الأقصى لخانة «كود الخصم» هو 50 حرفًا.');
    expect(translateApiMessageToArabic('Combo price must be 1,000,000 or less.')).toBe('الحد الأقصى لخانة «سعر الباقة» هو 1,000,000.');
    expect(translateApiMessageToArabic("Check the value of 'price'.")).toContain("'price'");
  });

  it('keeps names, numbers and states in the sentences that have them', () => {
    const ar = (text: string) => translateApiMessageToArabic(text);
    expect(ar('Only 3 item(s) of "Whey 2" are available.')).toBe('يتوفر 3 فقط من «Whey 2».');
    expect(ar('Only 3 item(s) of "Whey 2" are available at the flash sale price.')).toBe('يتوفر 3 فقط من «Whey 2» بسعر العرض المحدود.');
    expect(ar('"Whey 2" variant is no longer available.')).toBe('الخيار المحدد من «Whey 2» لم يعد متاحًا.');
    expect(ar('This promo code has reached its usage limit. It was removed from your cart. Please check the new total.')).toBe(
      'وصل رمز الخصم إلى الحد الأقصى للاستخدام، وتمت إزالته من سلتك. يرجى مراجعة الإجمالي الجديد.',
    );
    expect(ar('This is not possible while the order is "Shipped".')).toBe(`لا يمكن تنفيذ ذلك وحالة الطلب «${UI.statusShipped.ar}».`);
    expect(ar('Your order #12 has been confirmed. Total: AED 1,204.50')).toBe('تم تأكيد طلبك رقم 12. الإجمالي: 1,204.50 درهم.');
    expect(ar('No clear answer from the payment provider: Order #6 (Geidea), Service purchase #7 (Tabby).')).toBe(
      'لا يوجد رد واضح من شركة الدفع: الطلب رقم 6 (Geidea)، اشتراك الخدمة رقم 7 (Tabby).',
    );
  });

  it('reads the notifications the old site left in the list', () => {
    const ar = (text: string) => translateApiMessageToArabic(text);
    expect(ar('New order #7 has been placed by Sara. Total: ¤1,204.50')).toBe('طلب جديد رقم 7 من Sara. الإجمالي: 1,204.50 درهم.');
    expect(ar('Your order #7 has been confirmed. Total: \u200f1٬204٫50 د.إ.')).toBe('تم تأكيد طلبك رقم 7. الإجمالي: 1,204.50 درهم.');
    expect(ar('Your order #7 has been delivered successfully!')).toBe('تم توصيل طلبك رقم 7.');
    expect(ar('Return request #3 has been submitted for Order #7')).toBe('طلب إرجاع رقم 3 للطلب رقم 7.');
    expect(ar('Your return request #3 status has been updated to: Approved')).toBe(`طلب الإرجاع رقم 3: ${UI.statusApproved.ar}.`);
    expect(ar("'Bob's Whey' is now OUT OF STOCK and cannot be ordered.")).toBe('نفد «Bob\'s Whey» من المخزون.');
    expect(ar("'Whey', Variant : Mango - 2kg has only 2 units left (Alert threshold: 5)")).toBe(
      'مخزون «Whey» (Mango - 2kg) منخفض: المتبقي 2 (حد التنبيه 5).',
    );
    expect(ar('Variant Low Stock Alert')).toMatch(/[\u0600-\u06ff]/);
  });

  it('answers at once when there is nothing to translate', () => {
    let reply: unknown;
    http.get('/x').subscribe((body) => (reply = body));
    server.expectOne('/x').flush({ items: [], message: null });
    expect(reply).toEqual({ items: [], message: null });
  });

  it('leaves messages alone in English', async () => {
    TestBed.inject(LocaleService).setLocale('en');
    expect(((await get({ message: limit })) as Record<string, unknown>)['message']).toBe(limit);
  });
});
