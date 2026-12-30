import { ChangeDetectionStrategy, Component, inject, input } from '@angular/core';
import { RouterLink } from '@angular/router';
import { UI, UiKey } from '../../../core/i18n/ui-text';
import { LocaleService } from '../../../core/services/locale.service';
import { ResolvedShopGoal } from '../../../core/utils/shop-goals';

/** "How to choose": the three questions of the supplement finder, and the first one answered with a tap. */
@Component({
  selector: 'app-home-finder',
  standalone: true,
  imports: [RouterLink],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <section class="hf" [attr.aria-label]="t('homeChooseTitle')">
      <div class="hf__intro">
        <p class="hf__eyebrow">{{ t('finderCtaTitle') }}</p>
        <h2 class="hf__title display-title">{{ t('homeChooseTitle') }}</h2>
        <p class="hf__lead">{{ t('finderLead') }}</p>
        <ol class="hf__steps">
          @for (step of steps; track step.key) {
            <li>
              <span class="hf__step-icon" aria-hidden="true"><span class="material-icons">{{ step.icon }}</span></span>
              {{ t(step.key) }}
            </li>
          }
        </ol>
        <a class="hf__cta" routerLink="/finder">
          {{ t('homeChooseCta') }}<span class="material-icons rtl:-scale-x-100" aria-hidden="true">arrow_forward</span>
        </a>
      </div>

      @if (goals().length > 0) {
        <div class="hf__pick">
          <h3 class="hf__q">{{ t('finderQGoal') }}</h3>
          <div class="hf__goals">
            @for (goal of goals(); track goal.key) {
              <a class="hf__goal" routerLink="/finder" [queryParams]="{ goal: goal.key }">
                <span class="hf__goal-icon" aria-hidden="true"><span class="material-icons">{{ goal.icon }}</span></span>
                <span class="hf__goal-title">{{ t(goal.titleKey) }}</span>
                <span class="hf__goal-lead">{{ t(goal.leadKey) }}</span>
              </a>
            }
          </div>
        </div>
      }
    </section>
  `,
  styles: `
    :host { display: block; min-width: 0; }
    /* Soft colours that turn dark by themselves in dark mode; each step and goal has its own strong colour. */
    .hf { display: grid; gap: 1.5rem; padding: 1.5rem 1rem 1rem; border-radius: 1.25rem; border: 1px solid rgb(var(--rgb-ink-200)); background: linear-gradient(120deg, rgb(var(--rgb-brand-100)) 0%, rgb(var(--rgb-sky-soft)) 50%, rgb(var(--rgb-violet-soft)) 100%); color: rgb(var(--rgb-ink-900)); }
    .hf__eyebrow { margin: 0; color: rgb(var(--rgb-berry-fg)); font-size: 0.9375rem; font-weight: 800; }
    .hf__title { margin: 0.25rem 0 0; color: inherit; font-size: 1.75rem; font-weight: 800; line-height: 1.25; }
    .hf__lead { margin: 0.5rem 0 0; color: rgb(var(--rgb-ink-700)); font-size: 0.9375rem; line-height: 1.6; }
    .hf__steps { display: grid; gap: 0.6rem; margin: 1.1rem 0 0; padding: 0; list-style: none; }
    .hf__steps li { display: flex; align-items: center; gap: 0.7rem; font-size: 0.9375rem; font-weight: 600; }
    .hf__step-icon { display: grid; flex: none; place-items: center; width: 2.5rem; height: 2.5rem; border-radius: 0.75rem; background: rgb(var(--rgb-citrus-solid)); color: #fff; }
    .hf__steps li:nth-child(2) .hf__step-icon { background: rgb(var(--rgb-sky-solid)); }
    .hf__steps li:nth-child(3) .hf__step-icon { background: rgb(var(--rgb-violet-solid)); }
    .hf__step-icon .material-icons { font-size: 1.4rem; }
    .hf__cta {
      display: inline-flex; align-items: center; justify-content: center; gap: 0.4rem; min-height: 3.1rem; margin-top: 1.25rem; padding-inline: 1.5rem;
      border-radius: 999px; background: var(--grad-brand); color: #fff; box-shadow: 0 12px 22px -12px rgb(var(--rgb-brand-solid) / 0.9); font-size: 1rem; font-weight: 800; text-decoration: none;
    }
    .hf__cta:hover { filter: brightness(1.06); }
    .hf__cta:focus-visible { outline: 2px solid rgb(var(--rgb-brand-500)); outline-offset: 2px; }
    .hf__cta .material-icons { font-size: 1.25rem; }

    .hf__pick { min-width: 0; padding: 1rem 0.75rem 0.75rem; border-radius: 1rem; background: rgb(var(--rgb-surface-raised)); box-shadow: 0 18px 36px -28px rgb(var(--rgb-forest-deep) / 0.7); }
    .hf__q { margin: 0 0 0.75rem; padding-inline: 0.25rem; color: inherit; font-size: 1.15rem; font-weight: 800; line-height: 1.35; }
    .hf__goals { display: grid; grid-template-columns: repeat(2, minmax(0, 1fr)); gap: 0.6rem; }
    .hf__goal {
      --tone: var(--rgb-citrus-soft); --tone-solid: var(--rgb-citrus-solid);
      display: flex; flex-direction: column; gap: 0.3rem; min-width: 0; padding: 0.85rem; border-radius: 0.875rem; background: rgb(var(--tone)); color: rgb(var(--rgb-ink-900));
      text-decoration: none; transition: box-shadow 0.2s ease, transform 0.2s ease;
    }
    .hf__goal:nth-child(2) { --tone: var(--rgb-berry-soft); --tone-solid: var(--rgb-berry-solid); }
    .hf__goal:nth-child(3) { --tone: var(--rgb-brand-100); --tone-solid: var(--rgb-brand-solid); }
    .hf__goal:nth-child(4) { --tone: var(--rgb-violet-soft); --tone-solid: var(--rgb-violet-solid); }
    .hf__goal-icon { display: grid; place-items: center; width: 3.25rem; height: 3.25rem; margin-bottom: 0.3rem; border-radius: 1rem; background: rgb(var(--tone-solid)); color: #fff; }
    .hf__goal-icon .material-icons { font-size: 1.85rem; }
    .hf__goal-title { font-size: 1rem; font-weight: 800; line-height: 1.35; }
    .hf__goal-lead { color: rgb(var(--rgb-ink-600)); font-size: 0.8125rem; line-height: 1.5; }
    .hf__goal:focus-visible { outline: 3px solid rgb(var(--rgb-brand-500)); outline-offset: 2px; }
    @media (hover: hover) {
      .hf__goal:hover { box-shadow: 0 10px 22px -12px rgb(var(--tone-solid) / 0.7); }
      .hf__goal:hover .hf__goal-title { text-decoration: underline; text-underline-offset: 3px; }
    }
    @media (hover: hover) and (prefers-reduced-motion: no-preference) { .hf__goal:hover { transform: translateY(-2px); } }
    /* Phones: title, button and four small goal tiles; the steps are explained in the finder itself. */
    @media (max-width: 639.98px) {
      .hf { gap: 0.875rem; padding: 1.1rem 0.75rem 0.75rem; }
      .hf__intro { padding-inline: 0.25rem; }
      .hf__eyebrow, .hf__steps, .hf__goal-lead { display: none; }
      .hf__title { margin-top: 0; font-size: 1.375rem; }
      .hf__lead { margin-top: 0.3rem; font-size: 0.875rem; line-height: 1.5; }
      .hf__cta { width: 100%; min-height: 2.75rem; margin-top: 0.75rem; }
      .hf__pick { padding: 0.75rem 0.5rem 0.5rem; }
      .hf__q { margin-bottom: 0.5rem; font-size: 1rem; }
      .hf__goals { gap: 0.5rem; }
      .hf__goal { flex-direction: row; align-items: center; gap: 0.5rem; min-height: 3.5rem; padding: 0.5rem; }
      .hf__goal-icon { flex: none; width: 2.25rem; height: 2.25rem; margin: 0; border-radius: 0.7rem; }
      .hf__goal-icon .material-icons { font-size: 1.3rem; }
      .hf__goal-title { min-width: 0; font-size: 0.875rem; line-height: 1.3; }
    }
    @media (max-width: 384.98px) {
      .hf__pick { padding-inline: 0.35rem; }
      .hf__goals { gap: 0.35rem; }
      .hf__goal { gap: 0.35rem; padding: 0.35rem; }
      .hf__goal-icon { width: 1.65rem; height: 1.65rem; border-radius: 0.5rem; }
      .hf__goal-icon .material-icons { font-size: 1.05rem; }
      .hf__goal-title { font-size: 0.75rem; }
    }
    @media (min-width: 1024px) {
      .hf { grid-template-columns: minmax(0, 0.9fr) minmax(0, 1.1fr); align-items: center; gap: 2.5rem; padding: 1.5rem; padding-inline-start: 2.5rem; border-radius: 1.75rem; }
      .hf__title { font-size: 2.35rem; }
      .hf__lead, .hf__steps li { font-size: 1.0625rem; }
      .hf__pick { padding: 1.5rem; }
      .hf__q { font-size: 1.35rem; }
      .hf__goals { gap: 0.875rem; }
      .hf__goal { padding: 1.15rem; }
      .hf__goal-title { font-size: 1.125rem; }
      .hf__goal-lead { font-size: 0.9rem; }
    }
  `,
})
export class HomeFinderComponent {
  private readonly locale = inject(LocaleService);
  readonly goals = input<ResolvedShopGoal[]>([]);

  protected readonly steps: { key: UiKey; icon: string }[] = [
    { key: 'homeChooseStepGoal', icon: 'flag' },
    { key: 'homeChooseStepBudget', icon: 'payments' },
    { key: 'homeChooseStepPriority', icon: 'thumb_up' },
  ];

  protected t(key: UiKey): string {
    return this.locale.pick(UI[key].en, UI[key].ar);
  }
}
