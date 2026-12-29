import { ChangeDetectionStrategy, Component, inject } from '@angular/core';
import { ActivatedRoute, Router } from '@angular/router';
import { safeReturnUrl } from '../../core/utils/return-url';
import { UiLoadErrorComponent } from '../../shared/ui/ui-load-error.component';

/** Shown in place of an admin page while the server cannot say who is signed in. */
@Component({
  standalone: true,
  imports: [UiLoadErrorComponent],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div class="mx-auto flex min-h-screen max-w-lg items-center justify-center p-4">
      <ui-load-error class="w-full" [mainHeading]="true" (retry)="retry()" />
    </div>
  `,
})
export class AdminUnavailableComponent {
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);

  retry(): void {
    const page = safeReturnUrl(this.route.snapshot.queryParamMap.get('returnUrl')) ?? '/admin';
    void this.router.navigateByUrl(page, { replaceUrl: true });
  }
}
