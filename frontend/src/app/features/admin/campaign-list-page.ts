import { Directive, OnInit, computed, inject, signal } from '@angular/core';
import { Observable } from 'rxjs';
import { ADMIN_UI, AdminUiKey } from '../../core/i18n/admin-ui-text';
import { LocaleService } from '../../core/services/locale.service';
import { apiErrorMessage } from '../../core/utils/api-error';
import { CAMPAIGN_TABS, CAMPAIGN_VARIANT, CampaignState, CampaignTab } from '../../core/utils/campaign-status';
import { LatestRequest } from '../../core/utils/list-query';
import type { UiBadgeVariant, UiMenuItem, UiTableTab } from '../../shared/ui';
import { UiConfirmService } from '../../shared/ui/ui-confirm.service';
import { UiToastService } from '../../shared/ui/ui-toast.service';

interface Campaign {
  id: number;
  isActive: boolean;
  isDeleted?: boolean;
  state: CampaignState;
}

interface CampaignApi {
  toggle(id: number): Observable<unknown>;
  delete(id: number): Observable<unknown>;
  /** Only where a delete hides the record, so that it can come back. */
  restore?(id: number): Observable<unknown>;
}

const TAB_LABEL: Record<CampaignTab, AdminUiKey> = {
  live: 'campaignLive',
  scheduled: 'campaignScheduled',
  ended: 'campaignEnded',
  off: 'campaignOff',
  all: 'filterAll',
  deleted: 'deleted',
};

/** A list of dated offers staff switch on and off: promo codes, flash sales, combos, service offers. */
@Directive()
export abstract class CampaignListPage<T extends Campaign> implements OnInit {
  readonly locale = inject(LocaleService);
  private readonly confirmDialog = inject(UiConfirmService);
  private readonly toast = inject(UiToastService);
  private readonly latest = new LatestRequest();

  readonly items = signal<T[]>([]);
  readonly loading = signal(true);
  readonly error = signal<string | null>(null);
  readonly busyId = signal<number | null>(null);
  readonly view = signal<CampaignTab>('all');

  protected abstract readonly api: CampaignApi;
  /** Address of the edit page, without the id. */
  protected abstract readonly path: string;
  protected abstract readonly loadError: AdminUiKey;
  protected abstract readonly confirmDelete: AdminUiKey;
  protected abstract fetch(): Observable<T[]>;
  abstract displayName(item: T): string;

  readonly tabs = computed<UiTableTab[]>(() => {
    this.locale.isArabic();
    const tabs = CAMPAIGN_TABS.filter((value) => value !== 'deleted' || this.api.restore);
    return tabs.map((value) => ({
      value,
      label: this.t(TAB_LABEL[value]),
      count: this.items().filter((item) => this.inTab(item, value)).length,
    }));
  });

  readonly visible = computed(() => this.items().filter((item) => this.inTab(item, this.view())));

  t(key: AdminUiKey): string {
    return this.locale.pick(ADMIN_UI[key].en, ADMIN_UI[key].ar);
  }

  ngOnInit(): void {
    this.load();
  }

  load(): void {
    this.loading.set(true);
    this.error.set(null);
    this.latest.run(this.fetch(), {
      next: (items) => {
        this.items.set(items);
        this.loading.set(false);
      },
      error: (err: unknown) => {
        this.error.set(apiErrorMessage(err, this.t(this.loadError)));
        this.loading.set(false);
      },
    });
  }

  onTab(value: string): void {
    this.view.set(CAMPAIGN_TABS.find((tab) => tab === value) ?? 'all');
  }

  private inTab(item: T, tab: CampaignTab): boolean {
    if (item.isDeleted) return tab === 'deleted';
    return tab === 'all' || item.state === tab;
  }

  stateVariant(item: T): UiBadgeVariant {
    return item.isDeleted ? 'neutral' : CAMPAIGN_VARIANT[item.state];
  }

  stateLabel(item: T): string {
    return this.t(item.isDeleted ? 'deleted' : TAB_LABEL[item.state]);
  }

  rowMenu(item: T): UiMenuItem[] {
    if (item.isDeleted) return [{ id: 'restore', label: this.t('restoreProduct'), icon: 'restore_from_trash' }];
    return [
      { id: 'edit', label: this.t('edit'), icon: 'edit', link: [this.path, item.id] },
      item.isActive
        ? { id: 'toggle', label: this.t('turnOff'), icon: 'pause_circle' }
        : { id: 'toggle', label: this.t('turnOn'), icon: 'play_circle' },
      { id: 'delete', label: this.t('remove'), icon: 'delete_outline', danger: true, dividerBefore: true },
    ];
  }

  onRowAction(id: string, item: T): void {
    if (id === 'toggle') this.run(item, this.api.toggle(item.id), item.isActive ? 'turnedOff' : 'turnedOn');
    if (id === 'delete') void this.remove(item);
    if (id === 'restore') this.run(item, this.api.restore!(item.id), 'restoredSwitchedOff');
  }

  private async remove(item: T): Promise<void> {
    const consequence = this.t(this.api.restore ? 'deleteCanRestore' : 'actionCannotBeUndone');
    const ok = await this.confirmDialog.danger(this.t(this.confirmDelete), `${this.displayName(item)}. ${consequence}`, this.t('remove'));
    if (ok) this.run(item, this.api.delete(item.id), 'deletedToast');
  }

  /** The list is read again afterwards: only the server knows whether a switched-on offer is live. */
  private run(item: T, request: Observable<unknown>, done: AdminUiKey): void {
    this.busyId.set(item.id);
    request.subscribe({
      next: () => {
        this.toast.success(this.t(done));
        this.busyId.set(null);
        this.load();
      },
      error: (err: unknown) => {
        this.toast.failure(err, this.t('actionFailed'));
        this.busyId.set(null);
      },
    });
  }
}
