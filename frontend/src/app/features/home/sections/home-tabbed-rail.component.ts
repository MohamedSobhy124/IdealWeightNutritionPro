import { NgTemplateOutlet } from '@angular/common';
import { ChangeDetectionStrategy, Component, TemplateRef, computed, inject, input, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { UI, UiKey } from '../../../core/i18n/ui-text';
import { ProductListItem } from '../../../core/models/catalogue.models';
import { LocaleService } from '../../../core/services/locale.service';
import { UiProductRailComponent } from '../../../shared/ui';

export interface HomeRailTab {
  id: string;
  label: string;
  icon?: string;
  products: ProductListItem[];
  /** "See all" target for this tab. */
  link: string;
  params?: Record<string, string> | null;
}

/**
 * One compact section that holds several product rails behind pill tabs
 * (e.g. Best sellers / New / On sale, or one tab per department), so the page
 * stays short. Empty tabs are dropped; with one tab left it shows no tab row.
 */
@Component({
  selector: 'app-home-tabbed-rail',
  standalone: true,
  imports: [RouterLink, NgTemplateOutlet, UiProductRailComponent],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @if (visibleTabs().length > 0) {
      <section class="tr" [attr.aria-label]="heading()">
        <div class="tr__head">
          <h2 class="tr__title display-title">
            @if (icon()) {
              <span class="tr__icon" aria-hidden="true"><span class="material-icons">{{ icon() }}</span></span>
            }
            {{ heading() }}
          </h2>
          @if (current(); as tab) {
            <a class="tr__all" [routerLink]="tab.link" [queryParams]="tab.params ?? null">
              {{ t('viewAll') }}<span class="material-icons rtl:-scale-x-100" aria-hidden="true">chevron_right</span>
            </a>
          }
        </div>

        @if (visibleTabs().length > 1) {
          <div class="tr__tabs" role="tablist" [attr.aria-label]="heading()">
            @for (tab of visibleTabs(); track tab.id) {
              <button
                type="button"
                role="tab"
                class="tr__tab"
                [attr.id]="uid + '-tab-' + tab.id"
                [attr.aria-selected]="current()?.id === tab.id"
                [attr.aria-controls]="uid + '-panel'"
                [attr.tabindex]="current()?.id === tab.id ? 0 : -1"
                (click)="choice.set(tab.id)"
                (keydown)="onKey($event)"
              >
                @if (tab.icon) {
                  <span class="material-icons" aria-hidden="true">{{ tab.icon }}</span>
                }
                {{ tab.label }}
              </button>
            }
          </div>
        }

        @if (current(); as tab) {
          <div
            class="tr__panel"
            [attr.id]="uid + '-panel'"
            [attr.role]="visibleTabs().length > 1 ? 'tabpanel' : null"
            [attr.aria-labelledby]="visibleTabs().length > 1 ? uid + '-tab-' + tab.id : null"
          >
            @for (key of [tab.id]; track key) {
              <ui-product-rail class="tr__rail" [label]="tab.label" [prevLabel]="t('previousSlide')" [nextLabel]="t('nextSlide')">
                @for (p of tab.products; track p.id) {
                  <ng-container [ngTemplateOutlet]="cardTemplate()" [ngTemplateOutletContext]="{ $implicit: p }" />
                }
              </ui-product-rail>
            }
          </div>
        }
      </section>
    }
  `,
  styles: `
    :host { display: block; min-width: 0; }
    .tr__head { display: flex; align-items: center; justify-content: space-between; gap: 1rem; margin-bottom: 0.65rem; }
    .tr__title {
      display: flex;
      align-items: center;
      gap: 0.5rem;
      min-width: 0;
      margin: 0;
      font-size: 1.0625rem;
      font-weight: 800;
      line-height: 1.25;
      color: rgb(var(--rgb-ink-900));
    }
    .tr__icon {
      display: grid;
      place-items: center;
      flex: none;
      width: 1.9rem;
      height: 1.9rem;
      border-radius: 0.65rem;
      background: var(--grad-brand);
      color: #fff;
    }
    .tr__icon .material-icons { font-size: 1.1rem; }
    .tr__all {
      display: inline-flex;
      align-items: center;
      flex: none;
      min-height: 2rem;
      padding: 0.2rem 0.4rem 0.2rem 0.8rem;
      border-radius: 999px;
      background: rgb(var(--rgb-brand-500) / 0.1);
      color: rgb(var(--rgb-brand-700));
      font-size: 0.8rem;
      font-weight: 700;
      text-decoration: none;
      white-space: nowrap;
    }
    :host-context([dir='rtl']) .tr__all { padding: 0.2rem 0.8rem 0.2rem 0.4rem; }
    .tr__all .material-icons { font-size: 18px; }
    .tr__all:hover { background: rgb(var(--rgb-brand-500) / 0.16); }

    .tr__tabs {
      display: flex;
      gap: 0.4rem;
      margin-bottom: 0.75rem;
      padding: 0.1rem;
      overflow-x: auto;
      overscroll-behavior-x: contain;
      scrollbar-width: none;
    }
    .tr__tabs::-webkit-scrollbar { display: none; }
    .tr__tab {
      display: inline-flex;
      align-items: center;
      flex: none;
      gap: 0.3rem;
      min-height: 2.25rem;
      padding: 0.3rem 0.9rem;
      border-radius: 999px;
      border: 1px solid rgb(var(--rgb-ink-200));
      background: rgb(var(--rgb-surface-raised));
      color: rgb(var(--rgb-ink-700));
      font: inherit;
      font-size: 0.8125rem;
      font-weight: 700;
      white-space: nowrap;
      cursor: pointer;
      transition: background 0.2s ease, color 0.2s ease, border-color 0.2s ease, box-shadow 0.2s ease;
    }
    .tr__tab .material-icons { font-size: 16px; }
    .tr__tab:hover { border-color: rgb(var(--rgb-brand-500) / 0.5); }
    .tr__tab[aria-selected='true'] {
      border-color: transparent;
      background: var(--grad-brand);
      color: #fff;
      box-shadow: 0 8px 16px -10px rgb(var(--rgb-brand-600) / 0.9);
    }
    .tr__tab:focus-visible { outline: 2px solid rgb(var(--rgb-brand-500)); outline-offset: 2px; }
    .tr__rail { animation: tr-in 0.35s ease both; }
    @keyframes tr-in { from { opacity: 0; transform: translateY(6px); } to { opacity: 1; transform: none; } }

    @media (min-width: 640px) {
      .tr__title { font-size: 1.375rem; }
      .tr__icon { width: 2.25rem; height: 2.25rem; }
    }
    @media (prefers-reduced-motion: reduce) {
      .tr__rail { animation: none; }
    }
  `,
})
export class HomeTabbedRailComponent {
  private readonly locale = inject(LocaleService);
  private static nextId = 0;
  readonly uid = `trail-${HomeTabbedRailComponent.nextId++}`;

  readonly heading = input.required<string>();
  readonly icon = input<string | null>(null);
  readonly tabs = input<HomeRailTab[]>([]);
  readonly cardTemplate = input.required<TemplateRef<unknown>>();

  readonly choice = signal<string | null>(null);
  readonly visibleTabs = computed(() => this.tabs().filter((tab) => tab.products.length > 0));
  readonly current = computed<HomeRailTab | null>(() => {
    const tabs = this.visibleTabs();
    return tabs.find((tab) => tab.id === this.choice()) ?? tabs[0] ?? null;
  });

  t(key: UiKey): string {
    return this.locale.pick(UI[key].en, UI[key].ar);
  }

  /** Arrow keys move between tabs (mirrored in RTL), Home/End jump to the ends. */
  onKey(event: KeyboardEvent): void {
    const tabs = this.visibleTabs();
    const index = tabs.findIndex((tab) => tab.id === this.current()?.id);
    const rtl = (event.target as HTMLElement).closest('[dir="rtl"]') !== null;
    let next = index;
    if (event.key === 'ArrowRight') next = index + (rtl ? -1 : 1);
    else if (event.key === 'ArrowLeft') next = index + (rtl ? 1 : -1);
    else if (event.key === 'Home') next = 0;
    else if (event.key === 'End') next = tabs.length - 1;
    else return;
    event.preventDefault();
    next = (next + tabs.length) % tabs.length;
    this.choice.set(tabs[next].id);
    const list = (event.target as HTMLElement).parentElement;
    queueMicrotask(() => (list?.children[next] as HTMLElement | undefined)?.focus());
  }
}
