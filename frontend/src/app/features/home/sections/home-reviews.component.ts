import { ChangeDetectionStrategy, Component, inject, input } from '@angular/core';
import { UiRatingStarsComponent, UiSectionHeaderComponent, UiSkeletonComponent } from '../../../shared/ui';
import { UI, UiKey } from '../../../core/i18n/ui-text';
import { LocaleService } from '../../../core/services/locale.service';
import { RevealOnScrollDirective } from '../../../shared/directives/reveal-on-scroll.directive';

/** Genuine featured reviews with the average score; hidden when there are none. */
@Component({
  selector: 'app-home-reviews',
  standalone: true,
  imports: [UiRatingStarsComponent, UiSectionHeaderComponent, UiSkeletonComponent, RevealOnScrollDirective],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './home-reviews.component.html',
  styleUrl: './home-reviews.component.css',
})
export class HomeReviewsComponent {
  protected readonly locale = inject(LocaleService);
  readonly loading = input(false);
  readonly reviews = input<{ id: number; quote: string; author: string; location: string | null; rating: number; verified?: boolean }[]>([]);
  readonly summary = input<{ average: number; count: number } | null>(null);
  readonly summaryText = input('');

  t(key: UiKey): string {
    return this.locale.pick(UI[key].en, UI[key].ar);
  }
}
