import { ChangeDetectionStrategy, Component, DestroyRef, OnInit, computed, inject, input, signal } from '@angular/core';
import { ADMIN_UI, AdminUiKey } from '../../core/i18n/admin-ui-text';
import { AdminAnnouncement, AdminAnnouncementService, AnnouncedOffer } from '../../core/services/admin-announcement.service';
import { LocaleService } from '../../core/services/locale.service';
import { formatIwnDate } from '../../core/utils/iwn-date';
import { UiAlertComponent, UiCardComponent } from '../../shared/ui';
import { UiConfirmService } from '../../shared/ui/ui-confirm.service';
import { UiToastService } from '../../shared/ui/ui-toast.service';

const CHECK_EVERY_MS = 3000;

/** Emails newsletter subscribers about a flash sale or combo, and shows how the sending goes. */
@Component({
  selector: 'admin-offer-announcement',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [UiCardComponent, UiAlertComponent],
  template: `
    <ui-card [heading]="t('announceTitle')">
      <div class="flex flex-col gap-3 sm:flex-row sm:items-center sm:justify-between">
        <p class="m-0 text-sm text-ink-600">{{ t(blocked() ?? 'announceHint') }}</p>
        <button type="button" class="ui-btn-secondary ui-btn-sm shrink-0" (click)="send()" [disabled]="!!blocked() || busy()">
          <span class="material-icons !text-[18px]" aria-hidden="true">campaign</span>
          {{ t('announceSend') }}
        </button>
      </div>
      @if (last(); as a) {
        <ui-alert class="mt-4 block" [variant]="variant(a)" [message]="result(a)" />
      }
    </ui-card>
  `,
})
export class OfferAnnouncementComponent implements OnInit {
  private readonly api = inject(AdminAnnouncementService);
  private readonly locale = inject(LocaleService);
  private readonly confirmDialog = inject(UiConfirmService);
  private readonly toast = inject(UiToastService);

  readonly offer = input.required<AnnouncedOffer>();
  readonly offerId = input.required<number>();
  /** The saved offer is running now. */
  readonly live = input.required<boolean>();
  readonly hasItems = input.required<boolean>();
  /** The form above holds edits subscribers would not see. */
  readonly dirty = input.required<boolean>();

  readonly last = signal<AdminAnnouncement | null>(null);
  private readonly starting = signal(false);
  readonly busy = computed(() => this.starting() || this.last()?.status === 'sending');

  /** Why it cannot be sent now, or null. */
  readonly blocked = computed<AdminUiKey | null>(() => {
    if (!this.hasItems()) return 'announceNeedsItems';
    if (!this.live()) return 'announceNeedsLive';
    return this.dirty() ? 'announceNeedsSave' : null;
  });

  private timer: ReturnType<typeof setTimeout> | undefined;

  constructor() {
    inject(DestroyRef).onDestroy(() => clearTimeout(this.timer));
  }

  t(key: AdminUiKey): string {
    return this.locale.pick(ADMIN_UI[key].en, ADMIN_UI[key].ar);
  }

  ngOnInit(): void {
    this.check();
  }

  private check(): void {
    this.api.get(this.offer(), this.offerId()).subscribe({
      next: (announcement) => this.show(announcement),
      // Nothing is lost when one check fails: the next one tells.
      error: () => this.checkLater(),
    });
  }

  private show(announcement: AdminAnnouncement | null): void {
    this.last.set(announcement);
    if (announcement?.status === 'sending') this.checkLater();
  }

  private checkLater(): void {
    if (this.last()?.status !== 'sending') return;
    clearTimeout(this.timer);
    this.timer = setTimeout(() => this.check(), CHECK_EVERY_MS);
  }

  async send(): Promise<void> {
    const before = this.last();
    const again = before ? ` ${this.t('announceAgain').replace('{date}', this.when(before))}` : '';
    const ok = await this.confirmDialog.ask({
      title: this.t('announceConfirm'),
      message: this.t('announceConfirmMsg') + again,
      confirmLabel: this.t('announceSend'),
      icon: 'campaign',
    });
    if (!ok) return;
    this.starting.set(true);
    this.api.send(this.offer(), this.offerId()).subscribe({
      next: (announcement) => {
        this.starting.set(false);
        this.show(announcement);
      },
      error: (err) => {
        this.starting.set(false);
        this.toast.failure(err, this.t('actionFailed'));
      },
    });
  }

  private when(a: AdminAnnouncement): string {
    return formatIwnDate(a.startedAt, this.locale, 'dateTime');
  }

  variant(a: AdminAnnouncement): 'info' | 'success' | 'warning' {
    if (a.status === 'sending') return 'info';
    return a.status === 'stopped' || a.failed > 0 ? 'warning' : 'success';
  }

  result(a: AdminAnnouncement): string {
    const key = { sending: 'announceSending', sent: 'announceSent', stopped: 'announceStopped' } as const;
    const text = this.t(key[a.status])
      .replace('{sent}', String(a.sent))
      .replace('{total}', a.recipients == null ? '…' : String(a.recipients))
      .replace('{date}', this.when(a));
    return a.failed > 0 ? `${text} ${this.t('announceFailed').replace('{failed}', String(a.failed))}` : text;
  }
}
