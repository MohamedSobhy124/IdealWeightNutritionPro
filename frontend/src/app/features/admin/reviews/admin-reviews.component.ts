import { ChangeDetectionStrategy, Component, computed, inject, OnInit, signal, viewChild } from '@angular/core';
import { Params, RouterLink } from '@angular/router';
import { forkJoin, of } from 'rxjs';
import { catchError, map } from 'rxjs/operators';
import { ADMIN_UI, AdminUiKey } from '../../../core/i18n/admin-ui-text';
import { AdminReviewListItem } from '../../../core/models/review.models';
import { AuthService } from '../../../core/services/auth.service';
import { LocaleService } from '../../../core/services/locale.service';
import { ReviewService } from '../../../core/services/review.service';
import { ListQuery } from '../../../core/utils/list-query';
import { IwnDatePipe } from '../../../core/pipes/iwn-date.pipe';
import { UiConfirmService } from '../../../shared/ui/ui-confirm.service';
import { UiToastService } from '../../../shared/ui/ui-toast.service';
import {
  UiActionMenuComponent,
  UiBadgeComponent,
  UiCellDirective,
  UiDataTableComponent,
  UiPageHeaderComponent,
  type UiMenuItem,
  type UiTableColumn,
  type UiTableTab,
} from '../../../shared/ui';
import { PagedListPage } from '../paged-list-page';

@Component({
  changeDetection: ChangeDetectionStrategy.OnPush,
  standalone: true,
  imports: [
    RouterLink,
    IwnDatePipe,
    UiPageHeaderComponent,
    UiDataTableComponent,
    UiCellDirective,
    UiBadgeComponent,
    UiActionMenuComponent,
  ],
  templateUrl: './admin-reviews.component.html',
  styleUrl: './admin-reviews.component.css',
})
export class AdminReviewsComponent extends PagedListPage<AdminReviewListItem> implements OnInit {
  private readonly reviewsApi = inject(ReviewService);
  private readonly auth = inject(AuthService);
  readonly locale = inject(LocaleService);
  private readonly confirmDialog = inject(UiConfirmService);
  private readonly toast = inject(UiToastService);

  private readonly table = viewChild(UiDataTableComponent);

  /** Employees approve and hide reviews; deleting one, and the product pages, are for administrators. */
  readonly isAdmin = computed(() => this.auth.profile()?.roles.includes('Admin') ?? false);

  readonly busyId = signal<number | null>(null);
  readonly bulkBusy = signal(false);
  readonly selected = signal<AdminReviewListItem[]>([]);
  readonly status = signal('pending');

  readonly stars = [1, 2, 3, 4, 5];

  readonly tabs = computed<UiTableTab[]>(() => {
    this.locale.isArabic();
    return [
      { value: 'pending', label: this.t('filterPending') },
      { value: 'approved', label: this.t('filterApproved') },
      { value: 'all', label: this.t('filterAll') },
    ];
  });

  readonly selectedPending = computed(() => this.selected().filter((r) => !r.isApproved));

  t(key: AdminUiKey): string {
    return this.locale.pick(ADMIN_UI[key].en, ADMIN_UI[key].ar);
  }

  get cols(): UiTableColumn[] {
    return [
      { key: 'comment', header: this.t('reviewComment'), mobile: 'primary', hideable: false },
      { key: 'product', header: this.t('reviewProduct'), mobile: 'secondary' },
      { key: 'rating', header: this.t('reviewRating'), sortable: true },
      { key: 'status', header: this.t('reviewStatus') },
      { key: 'createdAt', header: this.t('date'), hideOnMobile: true, sortable: true },
      { key: 'actions', header: '', noExport: true, hideable: false, align: 'end', mobile: 'actions' },
    ];
  }

  rowMenu(item: AdminReviewListItem): UiMenuItem[] {
    return [
      item.isApproved
        ? { id: 'toggle', label: this.t('reviewPending'), icon: 'visibility_off' }
        : { id: 'toggle', label: this.t('approve'), icon: 'check' },
      { id: 'delete', label: this.t('deleteReview'), icon: 'delete_outline', danger: true, dividerBefore: true, hidden: !this.isAdmin() },
    ];
  }

  onRowAction(id: string, item: AdminReviewListItem): void {
    if (id === 'toggle') this.toggleApproval(item);
    if (id === 'delete') void this.deleteReview(item);
  }

  ngOnInit(): void {
    this.restore(['createdAt', 'rating']);
    const status = this.url.params.get('status');
    if (status === 'approved' || status === 'all') this.status.set(status);
    this.load();
  }

  protected fetch(query: ListQuery) {
    return this.reviewsApi.listAdmin(this.status(), query);
  }

  protected loadErrorText(): string {
    return this.t('loadReviewsError');
  }

  protected urlFilters(): Params {
    return { status: this.status() === 'pending' ? null : this.status() };
  }

  onTab(value: string): void {
    this.status.set(value);
    this.reload();
  }

  toggleApproval(item: AdminReviewListItem): void {
    this.busyId.set(item.id);
    this.reviewsApi.toggleApproval(item.id).subscribe({
      next: () => {
        this.toast.success(this.t('updated'));
        this.busyId.set(null);
        this.load();
      },
      error: (err) => {
        this.toast.failure(err, this.t('actionFailed'));
        this.busyId.set(null);
      },
    });
  }

  /** Approves the selected pending reviews (the API toggles, so approved ones are skipped). */
  approveSelected(): void {
    const targets = this.selectedPending();
    if (!targets.length) return;
    this.bulkBusy.set(true);
    forkJoin(
      targets.map((r) =>
        this.reviewsApi.toggleApproval(r.id).pipe(
          map(() => r.id),
          catchError(() => of(null)),
        ),
      ),
    ).subscribe((ids) => {
      const ok = ids.filter((x): x is number => x !== null);
      if (ok.length) this.toast.success(this.t('updated'));
      if (ok.length < ids.length) this.toast.error(this.t('bulkPartialFailed'));
      this.bulkBusy.set(false);
      this.table()?.clearSelection();
      this.load();
    });
  }

  async deleteReview(item: AdminReviewListItem): Promise<void> {
    const confirmed = await this.confirmDialog.danger(
      this.t('confirmDeleteReview'),
      `${item.userName}: “${(item.comment ?? '').slice(0, 80)}”. ${this.t('actionCannotBeUndone')}`,
      this.t('deleteReview'),
    );
    if (!confirmed) return;
    this.busyId.set(item.id);
    this.reviewsApi.deleteReview(item.id).subscribe({
      next: () => {
        this.toast.success(this.t('deletedToast'));
        this.busyId.set(null);
        this.load();
      },
      error: (err) => {
        this.toast.failure(err, this.t('actionFailed'));
        this.busyId.set(null);
      },
    });
  }
}
