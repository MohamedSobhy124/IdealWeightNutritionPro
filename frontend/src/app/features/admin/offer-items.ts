import { Directive, inject, input, model, signal } from '@angular/core';
import { Observable, catchError, finalize, forkJoin, map, of } from 'rxjs';
import { ADMIN_UI, AdminUiKey } from '../../core/i18n/admin-ui-text';
import { CatalogueService } from '../../core/services/catalogue.service';
import { LocaleService } from '../../core/services/locale.service';
import { UiConfirmService } from '../../shared/ui/ui-confirm.service';
import { UiToastService } from '../../shared/ui/ui-toast.service';

interface OfferItem {
  id: number;
  productId: number;
  productVariantId?: number;
  productTitle: string;
  productTitleAr?: string | null;
  variantName?: string;
  variantNameAr?: string;
}

/**
 * The products inside an offer, each changed where it stands. What is typed stays apart from the
 * saved product until the server took it, so it can be undone, saved alone or with the page.
 */
@Directive()
export abstract class OfferItems<T extends OfferItem, E extends object> {
  private readonly catalogue = inject(CatalogueService);
  private readonly confirm = inject(UiConfirmService);
  protected readonly toast = inject(UiToastService);
  readonly locale = inject(LocaleService);

  readonly offerId = input.required<number>();
  readonly items = model<T[]>([]);

  /** These fields save themselves, so they are no part of the page's form. */
  readonly alone = { standalone: true };
  readonly busyIds = signal<ReadonlySet<number>>(new Set());
  private readonly edits = signal<Record<number, E>>({});

  /** The fields staff can change, as they are saved. */
  protected abstract saved(item: T): E;
  abstract isValid(item: T): boolean;
  protected abstract sendEdit(item: T, edit: E): Observable<T>;
  protected abstract sendRemoval(item: T): Observable<unknown>;
  protected abstract readonly invalidText: AdminUiKey;
  protected abstract readonly removeQuestion: AdminUiKey;

  t(key: AdminUiKey): string {
    return this.locale.pick(ADMIN_UI[key].en, ADMIN_UI[key].ar);
  }

  picture(url: string | undefined): string {
    return url ? this.catalogue.resolveImageUrl(url, 56) : '';
  }

  title(item: T): string {
    return this.locale.pick(item.productTitle, item.productTitleAr);
  }

  variantName(item: T): string {
    return this.locale.pick(item.variantName ?? '', item.variantNameAr || item.variantName || '');
  }

  edit(item: T): E {
    return this.edits()[item.id] ?? this.saved(item);
  }

  change(item: T, change: Partial<E>): void {
    this.edits.update((all) => ({ ...all, [item.id]: { ...this.edit(item), ...change } }));
  }

  isChanged(item: T): boolean {
    const edit = this.edit(item);
    const saved = this.saved(item);
    return (Object.keys(saved) as (keyof E)[]).some((key) => edit[key] !== saved[key]);
  }

  hasEdits(): boolean {
    return this.items().some((item) => this.isChanged(item));
  }

  undo(item: T): void {
    this.edits.update(({ [item.id]: _, ...rest }) => rest);
  }

  /** Enter in these fields must not save the page's form around them. */
  onEnter(event: Event, action: () => void): void {
    event.preventDefault();
    action();
  }

  save(item: T): void {
    if (this.isChanged(item)) this.saveItems([item]).subscribe((ok) => ok && this.toast.success(this.t('saved')));
  }

  /** Saves every changed product; false when one of them could not be saved. */
  saveEdits(): Observable<boolean> {
    return this.saveItems(this.items().filter((item) => this.isChanged(item)));
  }

  private saveItems(items: T[]): Observable<boolean> {
    if (!items.length) return of(true);
    if (items.some((item) => !this.isValid(item))) {
      this.toast.error(this.t(this.invalidText));
      return of(false);
    }
    return forkJoin(items.map((item) => this.saveOne(item))).pipe(map((done) => done.every(Boolean)));
  }

  private saveOne(item: T): Observable<boolean> {
    this.setBusy(item.id, true);
    return this.sendEdit(item, this.edit(item)).pipe(
      map((saved) => {
        this.items.update((list) => list.map((i) => (i.id === item.id ? saved : i)));
        this.undo(item);
        return true;
      }),
      catchError((err: unknown) => {
        this.toast.failure(err, this.t('actionFailed'));
        return of(false);
      }),
      finalize(() => this.setBusy(item.id, false)),
    );
  }

  async remove(item: T): Promise<void> {
    if (!(await this.confirm.danger(this.t(this.removeQuestion), this.title(item), this.t('remove')))) return;
    this.setBusy(item.id, true);
    this.sendRemoval(item)
      .pipe(finalize(() => this.setBusy(item.id, false)))
      .subscribe({
        next: () => {
          this.items.update((list) => list.filter((i) => i.id !== item.id));
          this.undo(item);
        },
        error: (err: unknown) => this.toast.failure(err, this.t('actionFailed')),
      });
  }

  private setBusy(id: number, busy: boolean): void {
    this.busyIds.update((ids) => {
      const next = new Set(ids);
      if (busy) next.add(id);
      else next.delete(id);
      return next;
    });
  }
}
