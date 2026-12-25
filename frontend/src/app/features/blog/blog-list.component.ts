import { ChangeDetectionStrategy, Component, inject, OnInit, signal } from '@angular/core';
import { IwnDatePipe } from '../../core/pipes/iwn-date.pipe';
import { BlogService } from '../../core/services/blog.service';
import { CatalogueService } from '../../core/services/catalogue.service';
import { LocaleService } from '../../core/services/locale.service';
import { SeoService } from '../../core/services/seo.service';
import { itemListSchema } from '../../core/seo/structured-data';
import { UI, UiKey } from '../../core/i18n/ui-text';
import { BlogPostSummary } from '../../core/models/blog.models';
import {
  UiArticleCardComponent,
  UiEmptyStateComponent, UiLoadErrorComponent,
  UiPageHeaderComponent,
  UiSkeletonComponent,
} from '../../shared/ui';

@Component({
  changeDetection: ChangeDetectionStrategy.OnPush,
  standalone: true,
  imports: [
    IwnDatePipe,
    UiPageHeaderComponent,
    UiArticleCardComponent,
    UiSkeletonComponent,
    UiEmptyStateComponent, UiLoadErrorComponent,
  ],
  templateUrl: './blog-list.component.html',
  styleUrl: './blog-list.component.css',
})
export class BlogListComponent implements OnInit {
  private readonly blog = inject(BlogService);
  readonly catalogue = inject(CatalogueService);
  readonly locale = inject(LocaleService);
  private readonly seo = inject(SeoService);

  readonly posts = signal<BlogPostSummary[]>([]);
  readonly loading = signal(true);
  readonly error = signal<string | null>(null);

  t(key: UiKey): string {
    return this.locale.pick(UI[key].en, UI[key].ar);
  }

  displayTitle(post: BlogPostSummary): string {
    return this.locale.pick(post.title, post.titleAr);
  }

  displayExcerpt(post: BlogPostSummary): string {
    return this.locale.pick(post.excerpt, post.excerptAr);
  }

  displayCategory(post: BlogPostSummary): string {
    return this.locale.pick(post.category, post.categoryAr);
  }

  displayAuthor(post: BlogPostSummary): string {
    return this.locale.pick(post.author, post.authorAr);
  }

  ngOnInit(): void {
    this.load();
  }

  load(): void {
    this.loading.set(true);
    this.error.set(null);
    this.blog.listPosts().subscribe({
      next: (posts) => {
        this.posts.set(posts);
        this.loading.set(false);
        this.seo.setStructuredData(
          'blog-list',
          itemListSchema(
            this.t('blogTitle'),
            posts.map((post) => ({
              name: this.displayTitle(post),
              url: this.seo.localizedUrl(`/blog/${post.slug}`),
              image: this.seo.absoluteImageUrl(post.imageUrl),
            }))
          )
        );
      },
      error: () => {
        this.error.set(this.t('blogLoadError'));
        this.loading.set(false);
      },
    });
  }
}
