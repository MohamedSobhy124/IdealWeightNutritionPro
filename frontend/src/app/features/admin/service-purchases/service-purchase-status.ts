/** The words the API accepts, in the order staff choose from. */
export const SERVICE_PAYMENT_STATUSES = ['Pending', 'Approved', 'Rejected', 'Cancelled', 'Refunded'];
export const SERVICE_STATUSES = ['Active', 'Expired', 'Suspended', 'Cancelled'];

/** The payment is confirmed. "Paid" is an older word for it. */
export function isPaidService(paymentStatus: string): boolean {
  return paymentStatus === 'Approved' || paymentStatus === 'Paid';
}

/** The choices for one purchase. An older one may hold another word, and keeps it until staff choose. */
export function statusChoices(statuses: string[], current: string): string[] {
  return !current || statuses.includes(current) ? statuses : [current, ...statuses];
}
