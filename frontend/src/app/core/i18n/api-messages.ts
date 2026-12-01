/**
 * Arabic for the customer-facing messages the API sends in English (email codes, promo codes, newsletter).
 * Keep in step with OtpService, OtpMailer, PromoCodeService, ServiceCheckoutService, NewsletterService and the
 * checkout services on the backend. Unknown messages are returned unchanged.
 */
const API_MESSAGES_AR: { pattern: RegExp; ar: (match: RegExpMatchArray) => string }[] = [
  {
    pattern: /^Please wait (\d+) seconds? before requesting another code\.?$/i,
    ar: (m) => `يرجى الانتظار ${m[1]} ثانية قبل طلب رمز جديد.`,
  },
  { pattern: /^Please wait before requesting another code\.?$/i, ar: () => 'يرجى الانتظار قبل طلب رمز جديد.' },
  {
    pattern: /^Too many codes requested for this email\. Please try again later\.?$/i,
    ar: () => 'تم طلب عدد كبير من الرموز لهذا البريد. يرجى المحاولة لاحقًا.',
  },
  { pattern: /^Email and OTP are required\.?$/i, ar: () => 'البريد الإلكتروني ورمز التحقق مطلوبان.' },
  {
    pattern: /^OTP has expired or was not found\. Please request a new code\.?$/i,
    ar: () => 'انتهت صلاحية الرمز أو لم يُعثر عليه. يرجى طلب رمز جديد.',
  },
  {
    pattern: /^Too many failed attempts\. Please request a new code\.?$/i,
    ar: () => 'محاولات فاشلة كثيرة. يرجى طلب رمز جديد.',
  },
  {
    pattern: /^Invalid code\. (\d+) attempt\(s\) remaining\.?$/i,
    ar: (m) => `رمز غير صالح. المحاولات المتبقية: ${m[1]}.`,
  },
  { pattern: /^Invalid (verification )?code\.?$/i, ar: () => 'رمز التحقق غير صالح.' },
  {
    pattern: /^We couldn.t send the verification code right now\. Please try again shortly\.?$/i,
    ar: () => 'تعذّر إرسال رمز التحقق حاليًا. يرجى المحاولة بعد قليل.',
  },
  {
    pattern: /^Please verify your email with the one-time code\.?$/i,
    ar: () => 'يرجى تأكيد بريدك الإلكتروني برمز التحقق.',
  },
  { pattern: /^Please enter a valid email address\.?$/i, ar: () => 'يرجى إدخال بريد إلكتروني صحيح.' },
  { pattern: /^Email is required\.?$/i, ar: () => 'البريد الإلكتروني مطلوب.' },

  // Promo codes (cart and service checkout)
  { pattern: /^Please enter a promo code\.?$/i, ar: () => 'يرجى إدخال رمز الخصم.' },
  { pattern: /^Invalid or inactive promo code\.?$/i, ar: () => 'رمز الخصم غير صالح أو غير مفعّل.' },
  { pattern: /^Invalid promo code\.?$/i, ar: () => 'رمز الخصم غير صالح.' },
  { pattern: /^This promo code is not valid yet\.?$/i, ar: () => 'رمز الخصم غير ساري بعد.' },
  { pattern: /^This promo code has expired\.?$/i, ar: () => 'انتهت صلاحية رمز الخصم.' },
  { pattern: /^This promo code has reached its usage limit\.?$/i, ar: () => 'وصل رمز الخصم إلى الحد الأقصى للاستخدام.' },
  {
    pattern: /^You have already used this promo code the maximum number of times\.?$/i,
    ar: () => 'لقد استخدمت رمز الخصم هذا الحد الأقصى من المرات.',
  },
  {
    pattern: /^No items in your cart are eligible for this promo code\.?$/i,
    ar: () => 'لا توجد منتجات في سلتك مؤهلة لرمز الخصم هذا.',
  },
  {
    pattern: /^Minimum order amount of ([\d.,]+) AED is required for eligible items\.?$/i,
    ar: (m) => `يلزم حد أدنى للطلب قدره ${m[1]} درهم على المنتجات المؤهلة.`,
  },
  {
    pattern: /^Minimum amount of AED ([\d.,]+) is required\.?$/i,
    ar: (m) => `يلزم حد أدنى قدره ${m[1]} درهم.`,
  },
  { pattern: /^This promo code does not apply to your cart\.?$/i, ar: () => 'رمز الخصم لا ينطبق على سلتك.' },
  { pattern: /^This promo code does not apply to this service\.?$/i, ar: () => 'رمز الخصم لا ينطبق على هذه الخدمة.' },
  { pattern: /^This promo code does not apply\.?$/i, ar: () => 'رمز الخصم لا ينطبق.' },
  { pattern: /^Promo code applied\.?$/i, ar: () => 'تم تطبيق رمز الخصم.' },

  // Newsletter (footer and unsubscribe page)
  { pattern: /^This email is already subscribed\.?$/i, ar: () => 'هذا البريد مشترك بالفعل.' },
  { pattern: /^Subscription not found\.?$/i, ar: () => 'لم يتم العثور على اشتراك بهذا البريد.' },
  { pattern: /^You are already unsubscribed\.?$/i, ar: () => 'لقد ألغيت اشتراكك بالفعل.' },
  { pattern: /^Thank you for subscribing!?$/i, ar: () => 'شكرًا لاشتراكك!' },
  { pattern: /^You have been unsubscribed from our newsletter\.?$/i, ar: () => 'تم إلغاء اشتراكك في النشرة البريدية.' },
];

/** Show an API message in the reader's language (`pick` is LocaleService.pick). */
export function localizeApiMessage(message: string, pick: (en: string, ar: string) => string): string {
  const text = message.trim();
  for (const rule of API_MESSAGES_AR) {
    const match = text.match(rule.pattern);
    if (match) return pick(text, rule.ar(match));
  }
  return message;
}
