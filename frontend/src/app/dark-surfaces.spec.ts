import { provideHttpClient } from '@angular/common/http';
import { Type } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';

import { HomeServicesComponent } from './features/home/sections/home-services.component';
import { UiStepperComponent } from './shared/ui/ui-stepper.component';
import { UiTimelineComponent } from './shared/ui/ui-timeline.component';

/** Shared parts once kept a white box, or white text on a pale fill, in dark mode. */
describe('dark mode surfaces', () => {
  const root = document.documentElement;
  let wasDark: boolean;

  beforeEach(() => {
    wasDark = root.classList.contains('dark');
    root.classList.add('dark');
    TestBed.configureTestingModule({ providers: [provideRouter([]), provideHttpClient()] });
  });
  afterEach(() => root.classList.toggle('dark', wasDark));

  const rgb = (value: string) => (value.match(/[\d.]+/g) ?? []).map(Number);
  const render = <T>(type: Type<T>, inputs: Record<string, unknown>): HTMLElement => {
    const fixture = TestBed.createComponent(type);
    for (const [name, value] of Object.entries(inputs)) fixture.componentRef.setInput(name, value);
    fixture.detectChanges();
    return fixture.nativeElement;
  };
  const background = (el: Element) => rgb(getComputedStyle(el).backgroundColor);
  const SOLID = [11, 106, 86];

  it('draws the checkout steps on a dark card', () => {
    const el = render(UiStepperComponent, {
      steps: [{ label: 'A' }, { label: 'B' }],
      current: 0,
    });
    expect(Math.max(...background(el.querySelector('.checkout-stepper')!).slice(0, 3))).toBeLessThan(80);
    expect(background(el.querySelector('.checkout-stepper__dot--current')!)).toEqual(SOLID);
  });

  it('keeps a dark fill under the white timeline tick', () => {
    const el = render(UiTimelineComponent, { items: [{ title: 'Placed', completed: true }] });
    expect(background(el.querySelector('li > .rounded-full')!)).toEqual(SOLID);
  });

  it('keeps the white label of "Book now" readable on every service card', () => {
    const services = [1, 2, 3, 4].map((id) => ({ id, name: `Service ${id}`, slug: `service-${id}`, price: 100 }));
    const el = render(HomeServicesComponent, { services });
    const buttons = Array.from(el.querySelectorAll('.svc-card__book'));
    expect(buttons.length).toBe(4);
    const light = ([r, g, b]: number[]) =>
      [r, g, b].map((v) => v / 255).map((v) => (v <= 0.04045 ? v / 12.92 : ((v + 0.055) / 1.055) ** 2.4)).reduce((sum, v, i) => sum + v * [0.2126, 0.7152, 0.0722][i], 0);
    for (const button of buttons) {
      expect(getComputedStyle(button).color).toBe('rgb(255, 255, 255)');
      expect(1.05 / (light(background(button)) + 0.05)).toBeGreaterThanOrEqual(4.5);
    }
  });
});
