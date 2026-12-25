import { DecimalPipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, inject, OnInit, signal } from '@angular/core';
import { Observable } from 'rxjs';
import { ADMIN_UI, AdminUiKey } from '../../../core/i18n/admin-ui-text';
import { VideoBanner, VideoBannerService } from '../../../core/services/video-banner.service';
import { LocaleService } from '../../../core/services/locale.service';
import { UiConfirmService } from '../../../shared/ui/ui-confirm.service';
import { UiToastService } from '../../../shared/ui/ui-toast.service';
import {
  UiCardComponent,
  UiLoadErrorComponent,
  UiPageHeaderComponent,
  UiSkeletonComponent,
} from '../../../shared/ui';

@Component({
  changeDetection: ChangeDetectionStrategy.OnPush,
  standalone: true,
  imports: [DecimalPipe, UiLoadErrorComponent, UiPageHeaderComponent, UiCardComponent, UiSkeletonComponent],
  templateUrl: './admin-video-banner.component.html',
  styleUrl: './admin-video-banner.component.css',
})
export class AdminVideoBannerComponent implements OnInit {
  private readonly api = inject(VideoBannerService);
  readonly locale = inject(LocaleService);
  private readonly toast = inject(UiToastService);
  private readonly confirmDialog = inject(UiConfirmService);

  readonly banner = signal<VideoBanner | null>(null);
  readonly loading = signal(true);
  readonly error = signal<string | null>(null);
  readonly busy = signal(false);

  t(key: AdminUiKey): string {
    return this.locale.pick(ADMIN_UI[key].en, ADMIN_UI[key].ar);
  }

  ngOnInit(): void {
    this.load();
  }

  load(): void {
    this.loading.set(true);
    this.error.set(null);
    this.api.getAdminBanner().subscribe({
      next: (banner) => {
        this.banner.set(banner);
        this.loading.set(false);
      },
      error: () => {
        this.error.set(this.t('loadRecordError'));
        this.loading.set(false);
      },
    });
  }

  onVideoSelected(event: Event): void {
    this.upload(event, (file) => this.api.uploadVideo(file), 'videoUploaded');
  }

  onPosterSelected(event: Event): void {
    this.upload(event, (file) => this.api.uploadPoster(file), 'posterUploaded');
  }

  async removeVideo(): Promise<void> {
    if (!(await this.confirmDialog.danger(this.t('confirmDeleteVideo'), this.t('confirmDeleteVideoMsg'), this.t('deleteVideo')))) return;
    this.change(this.api.deleteVideo(), 'videoDeleted', 'deleteFailed');
  }

  async removePoster(): Promise<void> {
    if (!(await this.confirmDialog.danger(this.t('confirmDeletePoster'), undefined, this.t('deletePoster')))) return;
    this.change(this.api.deletePoster(), 'posterDeleted', 'deleteFailed');
  }

  private upload(event: Event, request: (file: File) => Observable<VideoBanner>, done: AdminUiKey): void {
    const input = event.target as HTMLInputElement;
    const file = input.files?.[0];
    // Cleared at once, so the same file can be chosen again after a failure.
    input.value = '';
    if (file) this.change(request(file), done, 'bannerUploadFailed');
  }

  private change(request: Observable<VideoBanner>, done: AdminUiKey, failed: AdminUiKey): void {
    this.busy.set(true);
    request.subscribe({
      next: (banner) => {
        this.banner.set(banner);
        this.toast.success(this.t(done));
        this.busy.set(false);
      },
      error: (err) => {
        this.toast.failure(err, this.t(failed));
        this.busy.set(false);
      },
    });
  }
}
