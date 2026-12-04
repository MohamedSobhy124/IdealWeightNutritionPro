import { ChangeDetectionStrategy, Component, inject, input } from '@angular/core';
import { UI, UiKey } from '../../../core/i18n/ui-text';
import { LocaleService } from '../../../core/services/locale.service';
import { RevealOnScrollDirective } from '../../../shared/directives/reveal-on-scroll.directive';

/** Why choose us: verifiable benefits only. */
@Component({
  selector: 'app-home-why',
  standalone: true,
  imports: [RevealOnScrollDirective],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './home-why.component.html',
  styleUrl: './home-why.component.css',
})
export class HomeWhyComponent {
  protected readonly locale = inject(LocaleService);
  readonly cards = input<{ icon: string; title: string; lead: string }[]>([]);

  t(key: UiKey): string {
    return this.locale.pick(UI[key].en, UI[key].ar);
  }
}
