import { UiKey } from '../i18n/ui-text';

export interface StoreBranch {
  nameKey: UiKey;
  addressKey: UiKey;
  mapUrl: string;
}

/** Physical branches (single source for the home page and footer). */
export const STORE_BRANCHES: readonly StoreBranch[] = [
  { nameKey: 'branchShamkha', addressKey: 'branchShamkhaAddress', mapUrl: 'https://maps.app.goo.gl/9SU1q2p69vfRTkMn8' },
  { nameKey: 'branchWathba', addressKey: 'branchWathbaAddress', mapUrl: 'https://maps.app.goo.gl/12J3mbtkGsk6FKLp9' },
];

/** Public store contact shown alongside the branches. */
export const STORE_CONTACT = {
  phoneDisplay: '+971 50 770 0559',
  phoneHref: 'tel:+971507700559',
  email: 'info@idealweightnutrition.ae',
} as const;
