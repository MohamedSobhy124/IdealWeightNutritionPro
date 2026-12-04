import { DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, inject, input } from '@angular/core';
import { UI, UiKey } from '../../../core/i18n/ui-text';
import { BlogPostSummary } from '../../../core/models/blog.models';
import { CatalogueService } from '../../../core/services/catalogue.service';
import { LocaleService } from '../../../core/services/locale.service';
import { UiArticleCardComponent, UiSectionHeaderComponent } from '../../../shared/ui';

/** Latest blog posts; renders nothing when there are none. */
@Component({
  selector: 'app-home-blog',
  standalone: true,
  imports: [DatePipe, UiArticleCardComponent, UiSectionHeaderComponent],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @if (posts().length > 0) {
      <section [attr.aria-label]="t('homeBlogTitle')">
        <ui-section-header
          [eyebrow]="t('homeBlogEyebrow')"
          [title]="t('homeBlogTitle')"
          [subtitle]="t('homeBlogLead')"
          [viewAllLink]="'/blog'"
          [viewAllLabel]="t('viewAll')"
        />
        <div class="hb">
          @for (post of posts().slice(0, 3); track post.id) {
            <ui-article-card
              [title]="locale.pick(post.title, post.titleAr || post.title)"
              [link]="['/blog', post.slug]"
              [imageUrl]="post.imageUrl ? catalogue.resolveImageUrl(post.imageUrl) : null"
              [excerpt]="locale.pick(post.excerpt, post.excerptAr || post.excerpt)"
              [category]="locale.pick(post.category, post.categoryAr || post.category)"
              [date]="(post.publishedDate | date: 'mediumDate') + ' · ' + post.readTime + ' ' + t('minRead')"
            />
          }
        </div>
      </section>
    }
  `,
  styles: `
    :host { display: block; }
    .hb { display: grid; gap: 1rem; }
    @media (min-width: 768px) { .hb { grid-template-columns: repeat(3, minmax(0, 1fr)); } }
  `,
})
export class HomeBlogComponent {
  protected readonly locale = inject(LocaleService);
  protected readonly catalogue = inject(CatalogueService);
  readonly posts = input<BlogPostSummary[]>([]);

  t(key: UiKey): string {
    return this.locale.pick(UI[key].en, UI[key].ar);
  }
}
