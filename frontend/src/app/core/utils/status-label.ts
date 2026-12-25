import { UiKey } from '../i18n/ui-text';

/** Known API status codes. Anything else is shown as the server sent it. */
const STATUS_KEYS: Record<string, UiKey> = {
  Pending: 'statusPending',
  Paid: 'statusPaid',
  Approved: 'statusApproved',
  Processing: 'statusProcessing',
  'Preparing Shiping': 'statusPreparingShipping',
  PreparingShipping: 'statusPreparingShipping',
  Shipped: 'statusShipped',
  OutForDelivery: 'statusOutForDelivery',
  Delivered: 'statusDelivered',
  Cancelled: 'statusCancelled',
  Refunded: 'statusRefunded',
  PartiallyRefunded: 'statusPartiallyRefunded',
  Returned: 'statusReturned',
  ReturnApproved: 'statusReturnApproved',
  ReturnRequested: 'statusReturnRequested',
  Rejected: 'statusRejected',
  Completed: 'statusCompleted',
  Processed: 'statusProcessed',
  Failed: 'statusFailed',
  ApprovedForDelayedPayment: 'statusDelayedPayment',
  Authorized: 'statusAuthorized',
  Active: 'statusActive',
  Expired: 'statusExpired',
  Suspended: 'statusSuspended',
};

export function serviceTypeLabel(type: string | null | undefined, t: (key: UiKey) => string): string {
  if (type === 'Online') return t('serviceTypeOnline');
  if (type === 'Offline') return t('serviceTypeOffline');
  return type ?? '';
}

export function statusLabel(status: string | null | undefined, t: (key: UiKey) => string): string {
  if (!status) return '';
  const key = STATUS_KEYS[status];
  return key ? t(key) : status;
}

const RETURN_CONDITION_KEYS: Record<string, UiKey> = {
  Unopened: 'returnConditionUnopened',
  Opened: 'returnConditionOpened',
  Damaged: 'returnConditionDamaged',
  Defective: 'returnConditionDefective',
};

export function returnConditionLabel(condition: string, t: (key: UiKey) => string): string {
  const key = RETURN_CONDITION_KEYS[condition];
  return key ? t(key) : condition;
}
