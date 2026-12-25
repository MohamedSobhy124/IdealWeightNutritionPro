import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { HomeHeroComponent } from './home-hero.component';

describe('HomeHeroComponent video', () => {
  const connection = Object.getOwnPropertyDescriptor(navigator, 'connection');

  function show(network: object | undefined, promos: object[] = []) {
    Object.defineProperty(navigator, 'connection', { configurable: true, value: network });
    TestBed.configureTestingModule({ providers: [provideRouter([])] });
    const fixture = TestBed.createComponent(HomeHeroComponent);
    fixture.componentRef.setInput('media', { video: '/videos/x.mp4', image: '/images/poster.jpg' });
    fixture.componentRef.setInput('promos', promos);
    fixture.detectChanges();
    return fixture.componentInstance as unknown as { showVideo(): boolean; videoTime(): boolean; goTo(i: number): void };
  }

  afterEach(() => {
    delete (navigator as { connection?: unknown }).connection;
    if (connection) Object.defineProperty(navigator, 'connection', connection);
  });

  it('is left out with data saver or a slow connection', () => {
    expect(show({ saveData: true, effectiveType: '4g' }).showVideo()).toBeFalse();
    TestBed.resetTestingModule();
    expect(show({ saveData: false, effectiveType: '3g' }).showVideo()).toBeFalse();
    TestBed.resetTestingModule();
    expect(show(undefined).showVideo()).toBe(!matchMedia('(prefers-reduced-motion: reduce)').matches);
  });

  it('waits until its banner is the one showing', () => {
    const hero = show(undefined, [{ kind: 'flash', title: 'Sale', link: ['/'], image: null }]);
    expect(hero.videoTime()).toBeFalse();
    hero.goTo(1);
    expect(hero.videoTime()).toBeTrue();
  });
});
