import { IwnDatePipe } from '../../core/pipes/iwn-date.pipe';
import { Component, computed, effect, HostListener, inject, OnDestroy, OnInit, signal } from '@angular/core';
import { Router } from '@angular/router';
import { Subscription } from 'rxjs';
import { UI, UiKey } from '../../core/i18n/ui-text';
import { NotificationDto } from '../../core/models/notification.models';
import { AuthService } from '../../core/services/auth.service';
import { LocaleService } from '../../core/services/locale.service';
import { NotificationHubService } from '../../core/services/notification-hub.service';
import { NotificationService } from '../../core/services/notification.service';

const DEFAULT_PRESENTATION = { icon: 'notifications', tone: 'bg-brand-50 text-brand-700' };

const NOTIFICATION_PRESENTATION: Record<string, { icon: string; tone: string }> = {
  Order: { icon: 'shopping_bag', tone: 'bg-success-soft text-success-fg' },
  ReturnRequest: { icon: 'assignment_return', tone: 'bg-info-soft text-info-fg' },
  StockAlert: { icon: 'inventory_2', tone: 'bg-warning-soft text-warning-fg' },
  Stock: { icon: 'event_busy', tone: 'bg-danger-soft text-danger-fg' },
  ServiceSubscription: { icon: 'workspace_premium', tone: 'bg-brand-50 text-brand-700' },
};

@Component({
  selector: 'app-notification-bell',
  standalone: true,
  imports: [IwnDatePipe],
  templateUrl: './notification-bell.component.html',
  styleUrl: './notification-bell.component.css',
})
export class NotificationBellComponent implements OnInit, OnDestroy {
  private readonly notificationsApi = inject(NotificationService);
  private readonly notificationHub = inject(NotificationHubService);
  private readonly auth = inject(AuthService);
  private readonly router = inject(Router);
  readonly locale = inject(LocaleService);

  readonly open = signal(false);
  readonly count = signal(0);
  readonly items = signal<NotificationDto[]>([]);
  readonly loading = signal(false);
  readonly busy = signal(false);

  /** Turns the English of the API into Arabic; null when the file could not be loaded. */
  private readonly toArabic = signal<((text: string) => string | null) | null | undefined>(undefined);
  /** The list waits for its Arabic, so it never shows up in English first. */
  readonly waitsForArabic = computed(() => this.locale.isArabic() && this.toArabic() === undefined);

  private pollTimer: ReturnType<typeof setInterval> | null = null;
  private hubSub: Subscription | null = null;

  constructor() {
    effect(() => {
      if (!this.open() || !this.waitsForArabic()) return;
      import('../../core/i18n/api-messages').then(
        (file) => this.toArabic.set(file.translateApiMessageToArabic),
        () => this.toArabic.set(null),
      );
    });
  }

  t(key: UiKey): string {
    return this.locale.pick(UI[key].en, UI[key].ar);
  }

  /** Title or sentence of a notification in the reader's language. */
  text(value: string): string {
    return (this.locale.isArabic() && this.toArabic()?.(value)) || value;
  }

  /** The API sends Bootstrap icon class names; map the notification type to a Material icon + tone instead. */
  presentation(item: NotificationDto): { icon: string; tone: string } {
    return NOTIFICATION_PRESENTATION[item.type] ?? DEFAULT_PRESENTATION;
  }

  timeAgo(value: string): string {
    const then = new Date(value).getTime();
    if (Number.isNaN(then)) return '';
    const seconds = Math.round((then - Date.now()) / 1000);
    const lang = this.locale.isArabic() ? 'ar' : 'en';
    const rtf = new Intl.RelativeTimeFormat(lang, { numeric: 'auto' });
    const abs = Math.abs(seconds);
    if (abs < 45) return rtf.format(0, 'second');
    if (abs < 3600) return rtf.format(Math.round(seconds / 60), 'minute');
    if (abs < 86_400) return rtf.format(Math.round(seconds / 3600), 'hour');
    if (abs < 604_800) return rtf.format(Math.round(seconds / 86_400), 'day');
    return new Intl.DateTimeFormat(lang, { day: 'numeric', month: 'short', year: 'numeric' }).format(then);
  }

  ngOnInit(): void {
    if (!this.auth.isAuthenticated()) return;

    this.refresh();
    this.notificationHub.connect();
    this.hubSub = this.notificationHub.received$.subscribe((notification) => {
      this.count.update((c) => c + 1);
      if (this.open()) {
        this.items.update((list) => [notification, ...list]);
      }
    });
    this.pollTimer = setInterval(() => this.refresh(), 300_000);
  }

  ngOnDestroy(): void {
    this.hubSub?.unsubscribe();
    if (this.pollTimer) clearInterval(this.pollTimer);
    this.notificationHub.disconnect();
  }

  @HostListener('document:click', ['$event'])
  onDocumentClick(event: MouseEvent): void {
    const target = event.target as HTMLElement;
    if (!target.closest('.notification-bell')) {
      this.open.set(false);
    }
  }

  toggle(): void {
    const next = !this.open();
    this.open.set(next);
    if (next) this.refresh();
  }

  refresh(): void {
    if (!this.auth.accessToken()) return;

    this.notificationsApi.getCount().subscribe({
      next: (res) => this.count.set(res.count),
    });

    if (this.open()) {
      this.loading.set(true);
      this.notificationsApi.getUnread().subscribe({
        next: (list) => {
          this.items.set(list);
          this.loading.set(false);
        },
        error: () => this.loading.set(false),
      });
    }
  }

  markAllRead(): void {
    this.busy.set(true);
    this.notificationsApi.markAllRead().subscribe({
      next: () => {
        this.count.set(0);
        this.items.set([]);
        this.busy.set(false);
      },
      error: () => this.busy.set(false),
    });
  }

  openNotification(item: NotificationDto): void {
    this.notificationsApi.markRead(item.id).subscribe({
      next: () => {
        this.items.update((list) => list.filter((n) => n.id !== item.id));
        this.count.update((c) => Math.max(0, c - 1));
      },
    });
    this.navigateLink(item.link);
    this.open.set(false);
  }

  /** Older customer notifications were stored with the staff address of the order or return. */
  private forReader(path: string): string {
    const roles = this.auth.profile()?.roles ?? [];
    if (roles.includes('Admin') || roles.includes('Employee')) return path;
    const staffPage = /^\/admin\/(orders|returns)\/(\d+)/.exec(path);
    if (staffPage) return staffPage[1] === 'orders' ? `/order/confirmation/${staffPage[2]}` : `/returns/${staffPage[2]}`;
    return path.startsWith('/admin') ? '/account' : path;
  }

  navigateLink(link: string): void {
    if (!link) return;
    try {
      const url = new URL(link, window.location.origin);
      if (url.origin === window.location.origin) {
        this.router.navigateByUrl(this.forReader(url.pathname + url.search + url.hash));
      } else {
        window.location.href = link;
      }
    } catch {
      if (link.startsWith('/')) {
        this.router.navigateByUrl(this.forReader(link));
      } else {
        window.location.href = link;
      }
    }
  }
}
