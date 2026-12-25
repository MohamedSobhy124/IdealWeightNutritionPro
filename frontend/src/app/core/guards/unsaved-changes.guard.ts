import { inject } from '@angular/core';
import { CanDeactivateFn } from '@angular/router';
import { UiConfirmOptions, UiConfirmService } from '../../shared/ui/ui-confirm.service';
import { ADMIN_UI } from '../i18n/admin-ui-text';
import { LocaleService } from '../services/locale.service';

/** Implemented by routed components that can hold unsaved edits. */
export interface HasUnsavedChanges {
  hasUnsavedChanges(): boolean;
}

/** The question asked before unsaved edits are thrown away. */
export function discardChangesQuestion(locale: LocaleService): UiConfirmOptions {
  const t = (key: keyof typeof ADMIN_UI) => locale.pick(ADMIN_UI[key].en, ADMIN_UI[key].ar);
  return {
    title: t('unsavedChangesTitle'),
    message: t('unsavedChangesMessage'),
    confirmLabel: t('discardChanges'),
    cancelLabel: t('keepEditing'),
    danger: true,
    icon: 'edit_off',
  };
}

/**
 * Asks for confirmation before leaving a form with unsaved edits.
 * Components should also handle `window:beforeunload` for tab close / reload.
 */
export const unsavedChangesGuard: CanDeactivateFn<HasUnsavedChanges> = (component) => {
  if (!component?.hasUnsavedChanges?.()) return true;
  return inject(UiConfirmService).ask(discardChangesQuestion(inject(LocaleService)));
};
