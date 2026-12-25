import { ADMIN_UI } from '../../core/i18n/admin-ui-text';
import { LocaleService } from '../../core/services/locale.service';

const ROLE_KEYS: Record<string, 'roleAdmin' | 'roleEmployee' | 'roleCompany' | 'roleCustomer'> = {
  Admin: 'roleAdmin',
  Employee: 'roleEmployee',
  Company: 'roleCompany',
  Customer: 'roleCustomer',
};

/** A role in the reader's language. A role we do not know keeps its own name. */
export function roleLabel(role: string, locale: LocaleService): string {
  const key = ROLE_KEYS[role];
  return key ? locale.pick(ADMIN_UI[key].en, ADMIN_UI[key].ar) : role;
}
