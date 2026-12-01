import { ChangeDetectionStrategy, Component, computed, effect, inject } from '@angular/core';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { toSignal } from '@angular/core/rxjs-interop';
import { DomSanitizer } from '@angular/platform-browser';
import { map } from 'rxjs/operators';
import { CONTENT_PAGES, ContentPageSlug } from '../../core/i18n/content-pages';
import { LocaleService } from '../../core/services/locale.service';
import { SeoService } from '../../core/services/seo.service';
import { plainText } from '../../core/seo/structured-data';
import { UI, UiKey } from '../../core/i18n/ui-text';
import { UiCardComponent, UiEmptyStateComponent, UiPageHeaderComponent } from '../../shared/ui';

@Component({
  changeDetection: ChangeDetectionStrategy.OnPush,
  standalone: true,
  imports: [RouterLink, UiCardComponent, UiPageHeaderComponent, UiEmptyStateComponent],
  templateUrl: './static-page.component.html',
  styleUrl: './static-page.component.css',
})
export class StaticPageComponent {
  private readonly route = inject(ActivatedRoute);
  private readonly seo = inject(SeoService);
  private readonly sanitizer = inject(DomSanitizer);
  readonly locale = inject(LocaleService);

  private readonly slug = toSignal(
    this.route.paramMap.pipe(map((params) => params.get('slug') as ContentPageSlug | null)),
    { initialValue: null }
  );

  readonly page = computed(() => {
    const slug = this.slug();
    return slug && CONTENT_PAGES[slug] ? CONTENT_PAGES[slug] : null;
  });

  readonly title = computed(() => {
    const p = this.page();
    return p ? this.locale.pick(p.title.en, p.title.ar) : '';
  });

  readonly body = computed(() => {
    const p = this.page();
    return p ? this.locale.pick(p.body.en, p.body.ar) : '';
  });
  readonly safeBody = computed(() =>
    this.sanitizer.bypassSecurityTrustHtml(this.body())
  );

  constructor() {
    effect(() => {
      const p = this.page();
      const slug = this.slug();
      if (!slug) return;
      if (!p) {
        // Unknown /page/<slug>: soft 404 on static hosting, so keep it out of the index.
        this.seo.applyPage({ title: this.t('seoNotFoundTitle'), noindex: true });
        return;
      }
      this.seo.applyPage({
        title: p.title.en,
        titleAr: p.title.ar,
        description: plainText(p.body.en, 160),
        descriptionAr: plainText(p.body.ar, 160),
        path: `/page/${slug}`,
      });
      this.seo.setBreadcrumbs([{ label: this.locale.pick(p.title.en, p.title.ar) }]);
    });
  }

  t(key: UiKey): string {
    return this.locale.pick(UI[key].en, UI[key].ar);
  }
}
