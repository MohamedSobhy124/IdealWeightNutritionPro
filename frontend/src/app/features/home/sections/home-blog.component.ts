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
      <section class="hb-band" [attr.aria-label]="t('homeBlogTitle')">
        <ui-section-header
          [eyebrow]="t('homeBlogEyebrow')"
          [title]="t('homeBlogTitle')"
          [subtitle]="t('homeBlogLead')"
          [viewAllLink]="'/blog'"
          [viewAllLabel]="t('viewAll')"
        />
        <div class="hb ui-stagger-children">
          @for (post of posts().slice(0, 3); track post.id; let i = $index) {
            <ui-article-card
              class="hb__card"
              [attr.data-tone]="['sky', 'berry', 'sun'][i % 3]"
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
    .hb-band {
      position: relative;
      overflow: hidden;
      border-radius: 1.75rem;
      border: 1px solid rgb(var(--rgb-ink-200) / 0.55);
      background: var(--grad-mesh);
      padding: 1.75rem 1.25rem;
    }
    @media (min-width: 640px) { .hb-band { padding: 2.5rem 2rem; } }
    @media (min-width: 1024px) { .hb-band { padding: 3rem; } }
    .hb { display: grid; gap: 1rem; }
    @media (min-width: 768px) { .hb { grid-template-columns: repeat(3, minmax(0, 1fr)); } }
    /* Coloured top edge per card. */
    .hb__card {
      --tone-ink: var(--rgb-brand-600);
      display: block;
      border-radius: 1.1rem;
      padding-top: 4px;
      background: rgb(var(--tone-ink));
      transition: transform 0.3s var(--ease-out), box-shadow 0.3s ease;
    }
    .hb__card[data-tone='sky'] { --tone-ink: var(--rgb-sky); }
    .hb__card[data-tone='berry'] { --tone-ink: var(--rgb-berry); }
    .hb__card[data-tone='sun'] { --tone-ink: var(--rgb-sun); }
    @media (hover: hover) {
      .hb__card:hover {
        transform: translateY(-4px);
        box-shadow: 0 22px 40px -22px rgb(var(--tone-ink) / 0.6);
      }
    }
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
